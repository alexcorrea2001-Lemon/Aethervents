using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;

namespace Aethervents.UI.Services;

/// <summary>Peticiones de sensores al servicio. Devuelven null si el servicio no responde.</summary>
public static class SensorClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    public static async Task<SensorSnapshot?> GetSnapshotAsync()
    {
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.SensorsGet, null, Timeout);
            return response.Ok ? IpcPayload.Read(response.Payload, AetherventsJson.Default.SensorSnapshot) : null;
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return null;
        }
    }

    public static async Task<SensorHistory?> GetHistoryAsync(string[] sensorIds, int seconds)
    {
        // El servicio admite pocos sensores por petición: con más, se piden por partes (o su línea no saldría).
        var parts = new List<SensorHistory>();
        foreach (var chunk in sensorIds.Chunk(SensorHistoryBuffer.MaxSensorsPerRequest))
        {
            if (await GetHistoryPartAsync(chunk, seconds) is not { } part)
                return null;
            parts.Add(part);
        }
        return HistoryMerge.Join(parts);
    }

    private static async Task<SensorHistory?> GetHistoryPartAsync(string[] sensorIds, int seconds)
    {
        try
        {
            var payload = IpcPayload.From(new SensorHistoryRequest(sensorIds, seconds),
                AetherventsJson.Default.SensorHistoryRequest);
            var response = await IpcClient.SendAsync(IpcMessageTypes.SensorsHistory, payload, Timeout);
            return response.Ok ? IpcPayload.Read(response.Payload, AetherventsJson.Default.SensorHistory) : null;
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return null;
        }
    }
}

/// <summary>
/// Repite una tarea al ritmo de los sensores mientras la vista está en pantalla.
/// Se detiene sola si la vista desaparece (por ejemplo, al cerrar la ventana a la bandeja).
/// </summary>
public sealed class SensorPoller
{
    private readonly FrameworkElement _view;
    private readonly Func<Task<int?>> _tick;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _busy;

    /// <param name="tick">Trabajo de cada ciclo. Devuelve el intervalo de los sensores en ms, si lo conoce.</param>
    public SensorPoller(FrameworkElement view, Func<Task<int?>> tick)
    {
        _view = view;
        _tick = tick;
        _timer.Tick += async (_, _) => await RunAsync();
        view.Loaded += (_, _) => Start();
        view.Unloaded += (_, _) => _timer.Stop();
    }

    private void Start()
    {
        _timer.Start();
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        if (!_view.IsLoaded)
        {
            _timer.Stop();
            return;
        }
        if (_busy)
            return;
        _busy = true;
        try
        {
            if (await _tick() is { } intervalMs && intervalMs > 0)
            {
                var interval = TimeSpan.FromMilliseconds(intervalMs);
                if (_timer.Interval != interval)
                    _timer.Interval = interval;
            }
        }
        finally
        {
            _busy = false;
        }
    }
}

/// <summary>Texto y colores de las lecturas.</summary>
public static class SensorFormat
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-ES");

    public static string Unit(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => " °C",
        SensorKind.Fan => " RPM",
        SensorKind.Load or SensorKind.Control => " %",
        SensorKind.Clock => " MHz",
        SensorKind.Power => " W",
        SensorKind.Voltage => " V",
        SensorKind.Data => " GB",
        _ => "",
    };

    public static string Value(SensorKind kind, float? value)
    {
        if (value is not { } v)
            return "—";
        string number = kind switch
        {
            SensorKind.Voltage => v.ToString("0.000", Culture),
            SensorKind.Clock => ClockFormat.Text(v),
            SensorKind.Fan => v.ToString("0", Culture),
            SensorKind.Data or SensorKind.Power => v.ToString("0.0", Culture),
            _ => v.ToString("0", Culture),
        };
        return number + Unit(kind);
    }

    public static string Value(SensorReading? reading) =>
        reading is null ? "—" : Value(reading.Kind, reading.Value);

    public static string KindName(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "Temperatura",
        SensorKind.Fan => "Ventilador",
        SensorKind.Load => "Carga",
        SensorKind.Clock => "Frecuencia",
        SensorKind.Power => "Consumo",
        SensorKind.Voltage => "Voltaje",
        SensorKind.Control => "Control",
        SensorKind.Data => "Datos",
        _ => "Otro",
    };

    /// <summary>Verde, ámbar o rojo según la temperatura; color de texto normal para el resto.</summary>
    public static Brush LevelBrush(SensorReading? reading, HardwareKind hardware)
    {
        string key = reading is { Kind: SensorKind.Temperature, Value: { } v }
            ? SensorRules.LevelOf(v, hardware) switch
            {
                TemperatureLevel.Normal => "Brush.Good",
                TemperatureLevel.Warm => "Brush.Warning",
                _ => "Brush.Critical",
            }
            : "Brush.Text";
        return (Brush)Application.Current.FindResource(key);
    }

    /// <summary>Colores de las series de las gráficas, distinguibles entre sí y con el tema oscuro y claro.</summary>
    public static readonly Brush[] SeriesBrushes =
    [
        Frozen("#2B8CF0"),
        Frozen("#F59E0B"),
        Frozen("#22C55E"),
        Frozen("#EC4899"),
        Frozen("#8B5CF6"),
        Frozen("#22C3E6"),
        Frozen("#F85149"),
        Frozen("#A3A3A3"),
        Frozen("#14B8A6"),
        Frozen("#B45309"),
    ];

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
