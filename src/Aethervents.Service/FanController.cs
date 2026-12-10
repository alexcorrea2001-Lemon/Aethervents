using Aethervents.Core;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>
/// Control de los ventiladores de la placa (chip Super I/O). Solo se usa desde el hilo de
/// <see cref="HardwareMonitor"/>: nunca se lee y escribe el chip a la vez desde dos sitios.
/// Las decisiones de seguridad están en <see cref="FanChannelLogic"/>; aquí solo se aplican.
/// Las tarjetas gráficas no se controlan en esta versión.
/// </summary>
public sealed class FanController(ILogger logger)
{
    /// <summary>
    /// Un canal. LibreHardwareMonitor da de alta los sensores de RPM tras la primera lectura,
    /// así que <see cref="FanSensor"/> se busca de nuevo en cada ciclo hasta encontrarlo.
    /// </summary>
    private sealed class Channel(IHardware chip, ISensor controlSensor, FanChannelLogic logic)
    {
        public IHardware Chip { get; } = chip;
        public ISensor ControlSensor { get; } = controlSensor;
        public IControl Control { get; } = controlSensor.Control;
        public FanChannelLogic Logic { get; } = logic;
        public ISensor? FanSensor { get; set; }

        public void PairFanSensor() =>
            FanSensor ??= Chip.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Fan && s.Index == ControlSensor.Index);
    }

    private readonly List<Channel> _channels = [];
    private readonly ThermalGuard _thermal = new();
    private readonly JsonSettingsStore<FanServiceData> _store =
        new(AetherventsPaths.FanServiceFile, SettingsJson.Default.FanServiceData, d => d.Normalize());
    private FanServiceData _data = new();
    private string? _note;

    public void Discover(Computer computer)
    {
        _data = _store.Load();
        var known = _data.PumpControlIds.ToHashSet(StringComparer.Ordinal);

        foreach (var chip in computer.Hardware.SelectMany(h => h.SubHardware.Prepend(h))
                     .Where(h => h.HardwareType == HardwareType.SuperIO))
        {
            foreach (var sensor in chip.Sensors.Where(s => s.SensorType == SensorType.Control && s.Control is not null))
            {
                string id = sensor.Identifier.ToString();
                var channel = new Channel(chip, sensor, new FanChannelLogic(id, known.Contains(id)));
                channel.PairFanSensor();
                _channels.Add(channel);
            }
        }

        _note = _channels.Count == 0
            ? "No hay ventiladores controlables: sin el chip de la placa (PawnIO) no se pueden controlar."
            : null;
        logger.LogInformation("Control de ventiladores: {Count} canales.", _channels.Count);
    }

    /// <summary>Un ciclo: aplica las reglas de seguridad y las órdenes del usuario a cada canal.</summary>
    public void Tick(SensorSnapshot snapshot)
    {
        var summary = SensorSummary.From(snapshot);
        var now = DateTimeOffset.UtcNow;
        _thermal.Update(now, summary.Cpu?.Temperature?.Value, summary.Gpu?.Temperature?.Value);

        bool pumpsChanged = false;
        foreach (var channel in _channels)
        {
            channel.PairFanSensor();
            var decision = channel.Logic.Evaluate(now, Rpm(channel), Duty(channel), _thermal.Override, _thermal.SensorsLost);
            Execute(channel, decision);

            if (channel.Logic.PumpJustDetected && !_data.PumpControlIds.Contains(channel.Logic.ControlId))
            {
                _data.PumpControlIds.Add(channel.Logic.ControlId);
                pumpsChanged = true;
                logger.LogWarning("Canal {Name} reconocido como bomba: {Reason}", channel.ControlSensor.Name, channel.Logic.LockReason);
            }
        }

        if (pumpsChanged)
        {
            try
            {
                _store.Save(_data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "No se pudo guardar la lista de bombas.");
            }
        }
    }

    public string? SetMode(FanSetRequest request)
    {
        if (Find(request.ControlId) is not { } channel)
            return "Ese ventilador no existe.";
        if (request.Mode == FanMode.Bios)
        {
            channel.Logic.SetBios();
            return null;
        }
        // Sin RPM no se puede reconocer una bomba ni ver si el ventilador se para.
        if (Rpm(channel) is null)
            return "Este canal no tiene lectura de RPM: no se puede controlar con seguridad.";
        return channel.Logic.TrySetManual(request.Duty ?? channel.Logic.ManualDuty);
    }

    public string? Identify(FanIdentifyRequest request) =>
        Find(request.ControlId) is { } channel
            ? channel.Logic.TryIdentify(DateTimeOffset.UtcNow)
            : "Ese ventilador no existe.";

    public void ReleaseAll()
    {
        foreach (var channel in _channels)
            channel.Logic.SetBios();
    }

    /// <summary>Al parar: devolver a la BIOS todo lo que se haya tocado.</summary>
    public void Shutdown()
    {
        foreach (var channel in _channels)
            Execute(channel, channel.Logic.Shutdown());
    }

    public FanStatus GetStatus()
    {
        if (_note is not null)
            return FanStatus.Unavailable(_note);

        var now = DateTimeOffset.UtcNow;
        var channels = _channels
            .Select(c => new FanChannelInfo(
                c.Logic.ControlId,
                c.FanSensor?.Identifier.ToString(),
                c.FanSensor?.Name ?? c.ControlSensor.Name,
                c.Logic.Mode,
                c.Logic.ManualDuty,
                SensorRules.Sanitize(SensorKind.Control, c.ControlSensor.Value),
                Rpm(c),
                c.Logic.LockReason,
                c.Logic.IdentifySecondsLeft(now),
                c.Logic.Warning))
            .ToArray();
        return new FanStatus(true, null, _thermal.Override, _thermal.SensorsLost, channels);
    }

    private Channel? Find(string controlId) =>
        _channels.FirstOrDefault(c => c.Logic.ControlId == controlId);

    private static float? Rpm(Channel channel) =>
        channel.FanSensor is null ? null : SensorRules.Sanitize(SensorKind.Fan, channel.FanSensor.Value);

    private static float? Duty(Channel channel) =>
        SensorRules.Sanitize(SensorKind.Control, channel.ControlSensor.Value);

    private void Execute(Channel channel, FanDecision decision)
    {
        try
        {
            switch (decision.Action)
            {
                case FanAction.SetSoftware:
                    channel.Control.SetSoftware(decision.Duty);
                    break;
                case FanAction.SetDefault:
                    channel.Control.SetDefault();
                    break;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fallo al escribir en el canal {Name}; se intenta devolver a la BIOS.", channel.ControlSensor.Name);
            try
            {
                channel.Control.SetDefault();
            }
            catch
            {
                // Se ha intentado; LibreHardwareMonitor también lo restaura al cerrar.
            }
        }
    }
}
