using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

public sealed record DetailItem(string Label, string Value);

public sealed record StatItem(string Label, string Value, Brush ValueBrush, string? Hint = null);

/// <summary>Tarjeta de un componente (CPU o GPU): valor principal, carga, detalles y gráfica.</summary>
public sealed class ComponentCardViewModel(string title, string glyph) : ObservableObject
{
    private string _name = "No detectado";
    private string _mainValue = "—";
    private Brush? _mainBrush = SensorFormat.LevelBrush(null, HardwareKind.Other);
    private double _loadPercent;
    private string _loadText = "—";
    private IReadOnlyList<DetailItem> _details = [];
    private IReadOnlyList<ChartSeries>? _chart;

    public string Title { get; } = title;
    public string Glyph { get; } = glyph;

    public string Name { get => _name; set => Set(ref _name, value); }
    public string MainValue { get => _mainValue; set => Set(ref _mainValue, value); }
    public Brush? MainBrush { get => _mainBrush; set => Set(ref _mainBrush, value); }
    public double LoadPercent { get => _loadPercent; set => Set(ref _loadPercent, value); }
    public string LoadText { get => _loadText; set => Set(ref _loadText, value); }
    public IReadOnlyList<DetailItem> Details { get => _details; set => Set(ref _details, value); }
    public IReadOnlyList<ChartSeries>? Chart { get => _chart; set => Set(ref _chart, value); }

    public string? TemperatureSensorId { get; private set; }

    public void Update(ComponentSummary? summary, HardwareKind kind, IEnumerable<DetailItem> extra)
    {
        if (summary is null)
        {
            Name = "No detectado";
            MainValue = "—";
            MainBrush = SensorFormat.LevelBrush(null, kind);
            LoadPercent = 0;
            LoadText = "—";
            Details = [];
            Chart = null;
            TemperatureSensorId = null;
            return;
        }

        Name = summary.Name;
        MainValue = SensorFormat.Value(summary.Temperature);
        MainBrush = SensorFormat.LevelBrush(summary.Temperature, kind);
        LoadPercent = summary.Load?.Value ?? 0;
        LoadText = SensorFormat.Value(summary.Load);
        TemperatureSensorId = summary.Temperature?.Id;

        var details = new List<DetailItem>
        {
            new("Consumo", SensorFormat.Value(summary.Power)),
            new("Frecuencia", SensorFormat.Value(summary.Clock)),
        };
        details.AddRange(extra);
        Details = details;
    }
}

/// <summary>
/// Vista general: CPU, GPU, memoria, ventiladores y discos, con las temperaturas de los últimos 5 minutos.
/// Pide los datos al servicio solo mientras la vista está en pantalla.
/// </summary>
public sealed class DashboardViewModel : ObservableObject
{
    private const int ChartSeconds = 300;

    private string? _notice;
    private string _memoryText = "—";
    private string _memoryDetail = "";
    private double _memoryPercent;
    private IReadOnlyList<StatItem> _fans = [];
    private IReadOnlyList<StatItem> _drives = [];
    private string _updatedText = "";

    public ComponentCardViewModel Cpu { get; } = new("Procesador", "");
    public ComponentCardViewModel Gpu { get; } = new("Tarjeta gráfica", "");

    /// <summary>Aviso destacado: servicio parado, sin PawnIO, esperando datos...</summary>
    public string? Notice
    {
        get => _notice;
        private set
        {
            if (Set(ref _notice, value))
                OnPropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    public string MemoryText { get => _memoryText; private set => Set(ref _memoryText, value); }
    public string MemoryDetail { get => _memoryDetail; private set => Set(ref _memoryDetail, value); }
    public double MemoryPercent { get => _memoryPercent; private set => Set(ref _memoryPercent, value); }
    public IReadOnlyList<StatItem> Fans
    {
        get => _fans;
        private set
        {
            if (Set(ref _fans, value))
                OnPropertyChanged(nameof(NoFans));
        }
    }

    public bool NoFans => _fans.Count == 0;
    public IReadOnlyList<StatItem> Drives { get => _drives; private set => Set(ref _drives, value); }
    public string UpdatedText { get => _updatedText; private set => Set(ref _updatedText, value); }

    /// <summary>Un ciclo: lectura actual + historial de las dos temperaturas principales.</summary>
    public async Task<int?> RefreshAsync()
    {
        var snapshot = await SensorClient.GetSnapshotAsync();
        if (snapshot is null)
        {
            Notice = App.Connection.IsConnected
                ? App.Connection.Status?.HardwareNote ?? "Esperando la primera lectura de los sensores..."
                : "El servicio de Aethervents no está en marcha: no hay datos de sensores.";
            return null;
        }

        Notice = App.Connection.Status?.HardwareNote;
        Apply(SensorSummary.From(snapshot));
        UpdatedText = $"Actualizado cada {snapshot.IntervalMs / 1000.0:0.#} s";

        await RefreshChartsAsync();
        return snapshot.IntervalMs;
    }

    private void Apply(SensorSummary summary)
    {
        Cpu.Update(summary.Cpu, HardwareKind.Cpu, []);
        Gpu.Update(summary.Gpu, HardwareKind.Gpu,
            summary.Gpu?.HotSpot is { } hot
                ? new[] { new DetailItem("Punto caliente", SensorFormat.Value(hot)) }
                : Array.Empty<DetailItem>());

        if (summary.Memory is { } mem)
        {
            MemoryPercent = mem.Load?.Value ?? 0;
            MemoryText = SensorFormat.Value(mem.Load);
            MemoryDetail = mem.Used?.Value is { } used && mem.TotalGb is { } total
                ? $"{used:0.0} de {total:0.0} GB en uso"
                : "";
        }

        var text = (Brush)System.Windows.Application.Current.FindResource("Brush.Text");
        var secondary = (Brush)System.Windows.Application.Current.FindResource("Brush.TextSecondary");
        Fans = summary.Fans
            .Select(f => f.Sensor.Value is 0f
                ? new StatItem(f.Label, "Parado", secondary, "0 RPM")
                : new StatItem(f.Label, SensorFormat.Value(f.Sensor), text))
            .ToArray();

        Drives = summary.Drives
            .Select(d => new StatItem(d.Name, SensorFormat.Value(d.Temperature),
                SensorFormat.LevelBrush(d.Temperature, HardwareKind.Storage)))
            .ToArray();
    }

    private async Task RefreshChartsAsync()
    {
        string[] ids = new[] { Cpu.TemperatureSensorId, Gpu.TemperatureSensorId }
            .OfType<string>()
            .ToArray();
        var history = await SensorClient.GetHistoryAsync(ids, ChartSeconds);
        if (history is null)
            return;

        Cpu.Chart = SeriesFor(history, Cpu.TemperatureSensorId, SensorFormat.SeriesBrushes[0]);
        Gpu.Chart = SeriesFor(history, Gpu.TemperatureSensorId, SensorFormat.SeriesBrushes[1]);
    }

    private static IReadOnlyList<ChartSeries>? SeriesFor(SensorHistory history, string? id, Brush brush) =>
        history.Series.FirstOrDefault(s => s.SensorId == id) is { } series
            ? [new ChartSeries(series.Values, brush)]
            : null;
}
