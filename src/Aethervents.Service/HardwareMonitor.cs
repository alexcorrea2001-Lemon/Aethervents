using System.Diagnostics;
using Aethervents.Core.Sensors;
using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>
/// Lee todos los sensores con LibreHardwareMonitor al intervalo configurado y publica la lectura
/// en <see cref="ServiceState"/>. Es el único hilo que toca el hardware: en la Fase 3 el control
/// de ventiladores se hará desde aquí también, para no leer y escribir a la vez el chip de la placa.
/// </summary>
public sealed class HardwareMonitor(ServiceState state, ILogger<HardwareMonitor> logger) : BackgroundService
{
    private const int MinDelayMs = 200;

    private Computer? _computer;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Abrir el hardware tarda unos segundos: que no retrase el arranque del servicio.
        await Task.Yield();

        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsMotherboardEnabled = true,
                IsStorageEnabled = true,
            };
            _computer.Open();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir el hardware.");
            state.SetHardware(false, "No se pudo acceder al hardware. Comprueba que el servicio se ejecuta como administrador.");
            return;
        }

        string? note = DescribeMissingHardware(_computer);
        state.SetHardware(true, note);
        if (note is not null)
            logger.LogWarning("{Note}", note);

        int consecutiveErrors = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            int interval = state.GetSettings().SensorIntervalMs;
            var watch = Stopwatch.StartNew();
            try
            {
                state.Publish(Read(_computer, interval));
                consecutiveErrors = 0;
            }
            catch (Exception ex)
            {
                // Un fallo puntual (un disco que se desconecta) no debe detener la lectura.
                if (consecutiveErrors++ < 3)
                    logger.LogWarning(ex, "Fallo al leer los sensores.");
            }

            long wait = Math.Max(MinDelayMs, interval - watch.ElapsedMilliseconds);
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(wait), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            _computer?.Close();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Fallo al cerrar el hardware.");
        }
    }

    private static SensorSnapshot Read(Computer computer, int intervalMs)
    {
        var hardware = new List<HardwareInfo>();
        var sensors = new List<SensorReading>(256);

        foreach (var hw in computer.Hardware)
            Visit(hw, -1, hardware, sensors);

        return new SensorSnapshot(DateTimeOffset.UtcNow, intervalMs, [.. hardware], [.. sensors]);
    }

    private static void Visit(IHardware hw, int parent, List<HardwareInfo> hardware, List<SensorReading> sensors)
    {
        hw.Update();
        int index = hardware.Count;
        hardware.Add(new HardwareInfo(hw.Identifier.ToString(), hw.Name, Map(hw.HardwareType), parent));

        foreach (var sensor in hw.Sensors)
        {
            if (Map(sensor.SensorType) is not { } kind || SensorRules.IsReferenceValue(kind, sensor.Name))
                continue;
            sensors.Add(new SensorReading(
                sensor.Identifier.ToString(), index, sensor.Name, kind,
                SensorRules.Sanitize(kind, sensor.Value),
                SensorRules.Sanitize(kind, sensor.Min),
                SensorRules.Sanitize(kind, sensor.Max)));
        }

        foreach (var sub in hw.SubHardware)
            Visit(sub, index, hardware, sensors);
    }

    /// <summary>Sin PawnIO, LibreHardwareMonitor ve la placa pero no su chip Super I/O (ventiladores y sondas).</summary>
    private static string? DescribeMissingHardware(Computer computer)
    {
        var board = computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Motherboard);
        if (board is null)
            return "No se ha detectado la placa base.";
        if (!board.SubHardware.Any(h => h.HardwareType == HardwareType.SuperIO))
            return "No se detecta el chip de sensores de la placa: faltan ventiladores y temperaturas de la placa. Instala el driver PawnIO y reinicia el servicio.";
        return null;
    }

    private static HardwareKind Map(HardwareType type) => type switch
    {
        HardwareType.Cpu => HardwareKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => HardwareKind.Gpu,
        HardwareType.Memory => HardwareKind.Memory,
        HardwareType.Motherboard => HardwareKind.Motherboard,
        HardwareType.SuperIO => HardwareKind.SuperIo,
        HardwareType.Storage => HardwareKind.Storage,
        _ => HardwareKind.Other,
    };

    /// <summary>Solo las magnitudes que muestra la interfaz; el resto no se envía.</summary>
    private static SensorKind? Map(SensorType type) => type switch
    {
        SensorType.Temperature => SensorKind.Temperature,
        SensorType.Fan => SensorKind.Fan,
        SensorType.Load => SensorKind.Load,
        SensorType.Clock => SensorKind.Clock,
        SensorType.Power => SensorKind.Power,
        SensorType.Voltage => SensorKind.Voltage,
        SensorType.Control => SensorKind.Control,
        SensorType.Data => SensorKind.Data,
        _ => null,
    };
}
