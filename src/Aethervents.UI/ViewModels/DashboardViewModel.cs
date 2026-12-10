using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

public sealed record DetailItem(string Label, string Value);

public sealed record StatItem(string Label, string Value, Brush ValueBrush, string? Hint = null);

/// <summary>Ventiladores de una misma función (caja, CPU, bomba...), con su título.</summary>
public sealed record StatGroup(string Title, IReadOnlyList<StatItem> Items);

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
    private IReadOnlyList<StatGroup> _fanGroups = [];
    private Aethervents.Core.Fans.FanStatus? _fanStatus;
    private string? _fanHint;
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
    public IReadOnlyList<StatGroup> FanGroups
    {
        get => _fanGroups;
        private set
        {
            if (Set(ref _fanGroups, value))
                OnPropertyChanged(nameof(NoFans));
        }
    }

    public bool NoFans => _fanGroups.Count == 0;

    /// <summary>Recordatorio de que se pueden nombrar los ventiladores, mientras queden sin clasificar.</summary>
    public string? FanHint { get => _fanHint; private set { if (Set(ref _fanHint, value)) OnPropertyChanged(nameof(HasFanHint)); } }

    public bool HasFanHint => FanHint is not null;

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
        _fanStatus = await FanClient.GetStatusAsync();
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

        ApplyFans(summary.Fans);

        Drives = summary.Drives
            .Select(d => new StatItem(d.Name, SensorFormat.Value(d.Temperature),
                SensorFormat.LevelBrush(d.Temperature, HardwareKind.Storage)))
            .ToArray();
    }

    /// <summary>
    /// Agrupa los ventiladores según la función que les dio el usuario, con su nombre.
    /// Los marcados «sin conectar» no se muestran. Los que no están clasificados van aparte: los de la
    /// gráfica con los suyos y el resto como «Placa base».
    /// </summary>
    private void ApplyFans(FanReading[] fans)
    {
        var prefs = SensorPreferencesService.Instance.Current;
        var text = (Brush)System.Windows.Application.Current.FindResource("Brush.Text");
        var secondary = (Brush)System.Windows.Application.Current.FindResource("Brush.TextSecondary");

        // Lo que sabe el servicio de cada ventilador: grupos y si está oculto.
        var channels = _fanStatus?.Channels ?? [];
        var byFanId = channels.Where(c => c.FanId is not null).ToDictionary(c => c.FanId!, StringComparer.Ordinal);
        var membersByLeader = channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);

        var groups = new SortedDictionary<int, (string Title, List<StatItem> Items)>();
        bool anyUnnamed = false;

        foreach (var fan in fans.OrderBy(f => f.Sensor.Name, StringComparer.CurrentCulture))
        {
            var role = prefs.RoleOf(fan.Sensor.Id);
            if (role == FanRole.Unused)
                continue;

            float?[] rpms = [fan.Sensor.Value];
            if (byFanId.TryGetValue(fan.Sensor.Id, out var channel))
            {
                if (channel.GroupLeader is not null)
                    continue; // unido a otro: sale en la línea de su grupo
                var members = membersByLeader[channel.ControlId].ToArray();
                if (FanVisibility.IsHidden(channel, members))
                    continue;
                rpms = members.Select(m => m.Rpm).Prepend(fan.Sensor.Value).ToArray();
            }

            (int order, string title) = role switch
            {
                FanRole.Case => (0, "Caja"),
                FanRole.Cpu => (1, "CPU y radiador"),
                FanRole.Pump => (2, "Bomba"),
                _ when fan.Hardware == HardwareKind.Gpu => (4, "Gráfica"),
                _ => (3, "Placa base"),
            };
            anyUnnamed |= !prefs.Names.ContainsKey(fan.Sensor.Id);

            string label = prefs.DisplayName(fan.Sensor.Id, fan.Sensor.Name, SensorKind.Fan);
            var culture = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            var item = rpms.All(r => r is 0f)
                ? new StatItem(label, "Parado", secondary, "0 RPM")
                : new StatItem(label,
                    string.Join(" · ", rpms.Select(r => r is { } v ? v.ToString("#,0", culture) : "—")) + " RPM", text);

            if (!groups.TryGetValue(order, out var group))
                groups[order] = group = (title, new List<StatItem>());
            group.Items.Add(item);
        }

        FanGroups = groups.Values.Select(g => new StatGroup(g.Title, g.Items)).ToArray();
        FanHint = anyUnnamed ? "Ponles nombre en Ventiladores, con el lápiz de cada uno." : null;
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
