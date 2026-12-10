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
/// También controla los ventiladores de las gráficas NVIDIA: en Auto siguen la temperatura de la GPU,
/// nunca bajan del 30 % (sin el modo 0 RPM) y en BIOS recuperan el control de fábrica de la gráfica.
/// </summary>
public sealed class FanController(ILogger logger)
{
    /// <summary>
    /// Un canal. LibreHardwareMonitor da de alta los sensores de RPM tras la primera lectura,
    /// así que <see cref="FanSensor"/> se busca de nuevo en cada ciclo hasta encontrarlo.
    /// </summary>
    private sealed class Channel(IHardware chip, ISensor controlSensor, FanChannelLogic logic, bool isGpu)
    {
        public IHardware Chip { get; } = chip;
        public bool IsGpu { get; } = isGpu;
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
    private float? _source;

    public void Discover(Computer computer)
    {
        _data = _store.Load();
        var known = _data.PumpControlIds.ToHashSet(StringComparer.Ordinal);

        // Placa (chip Super I/O) primero y después las gráficas NVIDIA.
        var chips = computer.Hardware.SelectMany(h => h.SubHardware.Prepend(h))
            .Where(h => h.HardwareType is HardwareType.SuperIO or HardwareType.GpuNvidia)
            .OrderBy(h => h.HardwareType == HardwareType.GpuNvidia);
        foreach (var chip in chips)
        {
            bool isGpu = chip.HardwareType == HardwareType.GpuNvidia;
            foreach (var sensor in chip.Sensors.Where(s => s.SensorType == SensorType.Control && s.Control is not null))
            {
                string id = sensor.Identifier.ToString();
                var logic = new FanChannelLogic(id, knownPump: !isGpu && known.Contains(id), canBePump: !isGpu);
                var channel = new Channel(chip, sensor, logic, isGpu);
                if (_data.Channels.TryGetValue(id, out var saved))
                    channel.Logic.Restore(saved.Mode, saved.ManualDuty);
                channel.PairFanSensor();
                _channels.Add(channel);
            }
        }

        _note = _channels.Count == 0
            ? "No hay ventiladores controlables: sin el chip de la placa (PawnIO) no se pueden controlar."
            : null;
        if (_channels.Count > 0 && !_channels.Any(c => !c.IsGpu))
            logger.LogWarning("Solo hay ventiladores de la gráfica: falta el chip de la placa (PawnIO).");
        logger.LogInformation("Control de ventiladores: {Count} canales, modo {Preset}.", _channels.Count, _data.Preset);
    }

    /// <summary>Un ciclo: aplica las reglas de seguridad y las órdenes del usuario a cada canal.</summary>
    public void Tick(SensorSnapshot snapshot)
    {
        var summary = SensorSummary.From(snapshot);
        var now = DateTimeOffset.UtcNow;
        float? cpu = summary.Cpu?.Temperature?.Value, gpu = summary.Gpu?.Temperature?.Value;
        _thermal.Update(now, cpu, gpu);
        _source = FanCurves.SourceTemperature(cpu, gpu);
        // La placa sigue la temperatura más alta; la gráfica, la suya.
        float? boardDuty = FanCurves.DutyFor(_data.Preset, _source);
        float? gpuDuty = FanCurves.DutyFor(_data.Preset, gpu);

        bool pumpsChanged = false;
        foreach (var channel in _channels)
        {
            channel.PairFanSensor();
            var decision = channel.Logic.Evaluate(now, Rpm(channel), Duty(channel), _thermal.Override, _thermal.SensorsLost,
                channel.IsGpu ? gpuDuty : boardDuty);
            Execute(channel, decision);

            if (channel.Logic.PumpJustDetected && !_data.PumpControlIds.Contains(channel.Logic.ControlId))
            {
                _data.PumpControlIds.Add(channel.Logic.ControlId);
                pumpsChanged = true;
                logger.LogWarning("Canal {Name} reconocido como bomba: {Reason}", channel.ControlSensor.Name, channel.Logic.LockReason);
            }
        }

        // Un canal que la seguridad ha devuelto a la BIOS (se paró) se guarda así.
        pumpsChanged |= SyncChannelConfig();
        if (pumpsChanged)
            Save();
    }

    private void Save()
    {
        try
        {
            _store.Save(_data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "No se pudo guardar la configuración de ventiladores.");
        }
    }

    /// <summary>Copia el modo de cada canal a los datos guardados. Devuelve true si algo cambió.</summary>
    private bool SyncChannelConfig()
    {
        bool changed = false;
        foreach (var channel in _channels)
        {
            var logic = channel.Logic;
            var config = new FanChannelConfig(logic.Mode, logic.ManualDuty);
            bool isDefault = logic.Mode == FanMode.Auto && logic.ManualDuty == 60f;
            if (isDefault)
            {
                changed |= _data.Channels.Remove(logic.ControlId);
            }
            else if (!_data.Channels.TryGetValue(logic.ControlId, out var saved) || saved != config)
            {
                _data.Channels[logic.ControlId] = config;
                changed = true;
            }
        }
        return changed;
    }

    public string? SetPreset(FanPresetRequest request)
    {
        if (!Enum.IsDefined(request.Preset))
            return "Modo no válido.";
        _data.Preset = request.Preset;
        Save();
        logger.LogInformation("Modo de ventiladores: {Preset}.", request.Preset);
        return null;
    }

    public string? SetMode(FanSetRequest request)
    {
        if (Find(request.ControlId) is not { } channel)
            return "Ese ventilador no existe.";
        // Sin RPM no se puede reconocer una bomba ni ver si el ventilador se para.
        if (request.Mode != FanMode.Bios && Rpm(channel) is null)
            return "Este canal no tiene lectura de RPM: no se puede controlar con seguridad.";

        var error = channel.Logic.TrySetMode(request.Mode, request.Duty);
        if (error is null && SyncChannelConfig())
            Save();
        return error;
    }

    public string? Identify(FanIdentifyRequest request) =>
        Find(request.ControlId) is { } channel
            ? channel.Logic.TryIdentify(DateTimeOffset.UtcNow)
            : "Ese ventilador no existe.";

    /// <summary>«Devolver todo a la BIOS»: modo general en BIOS y cada canal en Auto (que entonces no hace nada).</summary>
    public void ReleaseAll()
    {
        _data.Preset = FanPreset.Bios;
        foreach (var channel in _channels)
            channel.Logic.TrySetMode(FanMode.Auto);
        SyncChannelConfig();
        Save();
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
                c.Logic.Warning,
                c.Logic.Target,
                c.IsGpu))
            .ToArray();
        return new FanStatus(true, null, _thermal.Override, _thermal.SensorsLost, channels, _data.Preset, _source);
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
