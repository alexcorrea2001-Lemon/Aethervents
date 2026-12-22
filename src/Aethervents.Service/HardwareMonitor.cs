using System.Diagnostics;
using Aethervents.Core.Sensors;
using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>
/// Lee todos los sensores con LibreHardwareMonitor al intervalo configurado y publica la lectura
/// en <see cref="ServiceState"/>. Es el único hilo que toca el hardware: también aplica el control
/// de ventiladores (<see cref="FanController"/>), para no leer y escribir a la vez el chip de la placa.
/// </summary>
public sealed class HardwareMonitor(ServiceState state, ILogger<HardwareMonitor> logger) : BackgroundService
{
    private const int MinDelayMs = 200;

    private Computer? _computer;
    private FanController? _fans;
    private SensorSnapshot? _last;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Abrir el hardware tarda unos segundos: que no retrase el arranque del servicio.
        await Task.Yield();

        // Por fases: primero procesador y gráfica (lo que más se mira), y se publican ya;
        // después placa (ventiladores), memoria y discos, que es lo que más tarda.
        var startup = Stopwatch.StartNew();
        double? coreSeconds = null;
        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
            };
            _computer.Open();
            coreSeconds = startup.Elapsed.TotalSeconds;
            state.SetStartupTimes(coreSeconds, null);
            state.SetHardware(true, "Buscando la placa, la memoria y los discos…");
            try
            {
                _last = Read(_computer, state.GetSettings().SensorIntervalMs);
                state.Publish(_last);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Fallo en la primera lectura del procesador y la gráfica.");
            }

            _computer.IsMotherboardEnabled = true;
            _computer.IsMemoryEnabled = true;
            _computer.IsStorageEnabled = true;
            // Refrigeraciones líquidas y controladoras por USB (Corsair, NZXT, Lian Li…).
            _computer.IsControllerEnabled = true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir el hardware.");
            state.SetHardware(false, "No se pudo acceder al hardware. Comprueba que el servicio se ejecuta como administrador.");
            state.PublishFans(Aethervents.Core.Fans.FanStatus.Unavailable("No se pudo acceder al hardware."));
            FailPendingCommands("No se pudo acceder al hardware.");
            return;
        }

        _fans = new FanController(logger, state.LogActivity);
        try
        {
            _fans.Discover(_computer);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudieron preparar los ventiladores.");
        }

        double allSeconds = startup.Elapsed.TotalSeconds;
        state.SetStartupTimes(coreSeconds, allSeconds);
        logger.LogInformation("Hardware encontrado: procesador y gráfica en {Core:0.0} s, todo en {All:0.0} s.", coreSeconds, allSeconds);

        string? note = DescribeMissingHardware(_computer);
        state.SetHardware(true, note);
        state.LogActivity($"Servicio iniciado: hardware listo en {allSeconds:0} s." + (note is null ? "" : " " + note));
        if (note is not null)
            logger.LogWarning("{Note}", note);

        int consecutiveErrors = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            int interval = state.GetSettings().SensorIntervalMs;
            var watch = Stopwatch.StartNew();
            try
            {
                _last = Read(_computer, interval);
                state.Publish(_last);
                consecutiveErrors = 0;
            }
            catch (Exception ex)
            {
                // Un fallo puntual (un disco que se desconecta) no debe detener la lectura.
                if (consecutiveErrors++ < 3)
                    logger.LogWarning(ex, "Fallo al leer los sensores.");
            }
            TickFans();

            // Espera al siguiente ciclo, atendiendo al momento las órdenes de ventiladores.
            try
            {
                // Aunque la lectura haya tardado más que el intervalo se espera un mínimo y se atienden las órdenes.
                long left;
                do
                {
                    left = interval - watch.ElapsedMilliseconds;
                    if (!await state.WaitForCommandAsync(TimeSpan.FromMilliseconds(Math.Max(MinDelayMs, left)), stoppingToken))
                        break;
                    RunFanCommands();
                }
                while (left > 0);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void TickFans()
    {
        if (_fans is null || _last is null)
            return;
        try
        {
            _fans.Tick(_last);
            state.PublishFans(_fans.GetStatus());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fallo en el control de ventiladores.");
        }
    }

    private void RunFanCommands()
    {
        bool any = false;
        while (state.TryDequeueFanCommand(out var command))
        {
            any = true;
            if (_fans is null)
            {
                command.Done.TrySetResult("El control de ventiladores no está disponible.");
                continue;
            }
            try
            {
                command.Done.TrySetResult(command.Action(_fans));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Fallo al ejecutar una orden de ventiladores.");
                command.Done.TrySetResult("No se pudo aplicar la orden.");
            }
        }
        // Se aplica ya, con la última lectura de temperaturas.
        if (any)
            TickFans();
    }

    private void FailPendingCommands(string message)
    {
        while (state.TryDequeueFanCommand(out var command))
            command.Done.TrySetResult(message);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        // El bucle ya ha terminado: devolver a la BIOS los ventiladores tocados antes de cerrar.
        try
        {
            _fans?.Shutdown();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fallo al devolver los ventiladores a la BIOS.");
        }
        try
        {
            _computer?.Close();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Fallo al cerrar el hardware.");
        }
    }

    /// <summary>Componentes que fallaron en la última lectura (para apuntarlo una vez y no en cada ciclo).</summary>
    private readonly HashSet<string> _failing = new(StringComparer.Ordinal);

    private SensorSnapshot Read(Computer computer, int intervalMs)
    {
        var hardware = new List<HardwareInfo>();
        var sensors = new List<SensorReading>(256);

        foreach (var hw in computer.Hardware)
            Visit(hw, -1, hardware, sensors);

        return new SensorSnapshot(DateTimeOffset.UtcNow, intervalMs, [.. hardware], [.. sensors]);
    }

    private void Visit(IHardware hw, int parent, List<HardwareInfo> hardware, List<SensorReading> sensors)
    {
        // Si falla un componente (un disco que se desconecta), los demás se siguen leyendo y él se queda sin valores.
        string hwId = hw.Identifier.ToString();
        bool ok = true;
        try
        {
            hw.Update();
            _failing.Remove(hwId);
        }
        catch (Exception ex)
        {
            ok = false;
            if (_failing.Add(hwId))
                logger.LogWarning(ex, "Fallo al leer {Hardware}.", hw.Name);
        }
        int index = hardware.Count;
        hardware.Add(new HardwareInfo(hwId, hw.Name, Map(hw.HardwareType), parent));

        foreach (var sensor in hw.Sensors)
        {
            // La biblioteca guarda en memoria 24 h de valores de cada sensor; Aethervents lleva su propio historial.
            if (sensor.ValuesTimeWindow != TimeSpan.Zero)
                sensor.ValuesTimeWindow = TimeSpan.Zero;
            if (Map(sensor.SensorType) is not { } kind || SensorRules.IsReferenceValue(kind, sensor.Name))
                continue;
            sensors.Add(new SensorReading(
                sensor.Identifier.ToString(), index, sensor.Name, kind,
                ok ? SensorRules.Sanitize(kind, sensor.Value) : null,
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
        HardwareType.Cooler => HardwareKind.Cooler,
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
