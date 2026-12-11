using System.Collections.ObjectModel;
using System.Windows.Media;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

public sealed record DetailItem(string Label, string Value);

public sealed record StatItem(string Label, string Value, Brush ValueBrush, string? Hint = null);

/// <summary>Ventiladores de una misma función (caja, CPU, bomba...), con su título.</summary>
public sealed record StatGroup(string Title, IReadOnlyList<StatItem> Items);

/// <summary>Tarjeta pequeña del Inicio (memoria, ventiladores o almacenamiento). La plantilla se elige por su Id.</summary>
public sealed record DashboardTile(string Id, DashboardViewModel Owner);

/// <summary>Fila del panel «Personalizar»: una tarjeta, si se ve y botones para moverla.</summary>
public sealed class DashboardCardOption : ObservableObject
{
    private readonly DashboardViewModel _owner;

    public DashboardCardOption(DashboardViewModel owner, string id)
    {
        _owner = owner;
        Id = id;
        UpCommand = new RelayCommand(_ => _owner.MoveCard(Id, -1));
        DownCommand = new RelayCommand(_ => _owner.MoveCard(Id, +1));
    }

    public string Id { get; }
    public string Title => DashboardLayout.Title(Id);
    public string RowText => DashboardLayout.IsLarge(Id) ? "Fila de arriba" : "Fila de abajo";
    public RelayCommand UpCommand { get; }
    public RelayCommand DownCommand { get; }

    public bool IsVisible
    {
        get => _owner.Layout.IsVisible(Id);
        set
        {
            _owner.Layout.SetVisible(Id, value);
            OnPropertyChanged();
            _owner.LayoutChanged();
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsVisible));
}

/// <summary>Tarjeta de un componente (CPU o GPU): valor principal, carga, detalles y gráfica.</summary>
public sealed class ComponentCardViewModel(string title, string glyph) : ObservableObject
{
    private bool _showChart = true;

    /// <summary>Gráfica de los últimos 5 minutos (se puede quitar en «Personalizar»).</summary>
    public bool ShowChart { get => _showChart; set => Set(ref _showChart, value); }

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
    private static readonly TimeSpan ActiveEditHold = TimeSpan.FromSeconds(3);

    private string? _notice;
    private string _memoryText = "—";
    private string _memoryDetail = "";
    private double _memoryPercent;
    private IReadOnlyList<StatGroup> _fanGroups = [];
    private Aethervents.Core.Fans.FanStatus? _fanStatus;
    private string? _fanHint;
    private IReadOnlyList<StatItem> _drives = [];
    private string _updatedText = "";
    private bool _isCustomizing;
    private string _curvesKey = "";
    private string? _activeKey;
    private bool _updatingActive;
    private DateTime _lastActiveEdit = DateTime.MinValue;
    private IReadOnlyList<ChoiceOption<string?>> _fanModes = [];
    private string _fanModeHint = "";

    public DashboardViewModel()
    {
        Layout = App.UiSettings.Dashboard;
        Layout.Normalize();
        CardOptions = Layout.Cards.Select(c => new DashboardCardOption(this, c.Id)).ToList();
        CustomizeCommand = new RelayCommand(_ => IsCustomizing = !IsCustomizing);
        ResetLayoutCommand = new RelayCommand(_ =>
        {
            Layout.Reset();
            ReorderOptions();
            OnPropertyChanged(nameof(ShowCharts));
            OnPropertyChanged(nameof(ShowFanQuickControl));
            LayoutChanged();
        });
        ApplyLayout();
    }

    // ---------- Personalizar ----------

    public DashboardLayout Layout { get; }

    public RelayCommand CustomizeCommand { get; }
    public RelayCommand ResetLayoutCommand { get; }

    public bool IsCustomizing { get => _isCustomizing; set => Set(ref _isCustomizing, value); }

    /// <summary>Filas del panel «Personalizar», en el orden actual.</summary>
    public ObservableCollection<DashboardCardOption> CardOptionsView { get; } = [];

    private List<DashboardCardOption> CardOptions { get; }

    /// <summary>Tarjetas grandes visibles (CPU y GPU), en orden.</summary>
    public ObservableCollection<ComponentCardViewModel> LargeCards { get; } = [];

    /// <summary>Tarjetas pequeñas visibles, en orden.</summary>
    public ObservableCollection<DashboardTile> SmallCards { get; } = [];

    public int LargeColumns => Math.Max(1, LargeCards.Count);
    public int SmallColumns => Math.Max(1, SmallCards.Count);
    public bool HasLargeCards => LargeCards.Count > 0;
    public bool HasSmallCards => SmallCards.Count > 0;
    public bool NothingVisible => !HasLargeCards && !HasSmallCards;

    public bool ShowCharts
    {
        get => Layout.ShowCharts;
        set
        {
            Layout.ShowCharts = value;
            OnPropertyChanged();
            LayoutChanged();
        }
    }

    public bool ShowFanQuickControl
    {
        get => Layout.ShowFanQuickControl;
        set
        {
            Layout.ShowFanQuickControl = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFanModes));
            LayoutChanged();
        }
    }

    public void MoveCard(string id, int delta)
    {
        if (!Layout.Move(id, delta))
            return;
        ReorderOptions();
        LayoutChanged();
    }

    /// <summary>Aplica el diseño y lo guarda en ui.json.</summary>
    public void LayoutChanged()
    {
        ApplyLayout();
        try
        {
            App.UiStore.Save(App.UiSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "No se pudo guardar el diseño del Inicio: " + ex.Message;
        }
    }

    private void ReorderOptions()
    {
        CardOptions.Sort((a, b) => Layout.Cards.FindIndex(c => c.Id == a.Id).CompareTo(Layout.Cards.FindIndex(c => c.Id == b.Id)));
        foreach (var option in CardOptions)
            option.Refresh();
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        if (!CardOptionsView.SequenceEqual(CardOptions))
        {
            CardOptionsView.Clear();
            foreach (var option in CardOptions)
                CardOptionsView.Add(option);
        }

        LargeCards.Clear();
        foreach (var id in Layout.VisibleIn(large: true))
            LargeCards.Add(id == DashboardLayout.Cpu ? Cpu : Gpu);
        SmallCards.Clear();
        foreach (var id in Layout.VisibleIn(large: false))
            SmallCards.Add(new DashboardTile(id, this));

        Cpu.ShowChart = Gpu.ShowChart = Layout.ShowCharts;
        OnPropertyChanged(nameof(LargeColumns));
        OnPropertyChanged(nameof(SmallColumns));
        OnPropertyChanged(nameof(HasLargeCards));
        OnPropertyChanged(nameof(HasSmallCards));
        OnPropertyChanged(nameof(NothingVisible));
    }

    // ---------- Cambio rápido de los ventiladores ----------

    /// <summary>BIOS y todas las curvas: cambian el modo general (lo que siguen los ventiladores en «Modo general»).</summary>
    public IReadOnlyList<ChoiceOption<string?>> FanModes { get => _fanModes; private set => Set(ref _fanModes, value); }

    public string FanModeHint { get => _fanModeHint; private set => Set(ref _fanModeHint, value); }

    public bool HasFanModes => FanModes.Count > 0 && ShowFanQuickControl;

    private void UpdateFanModes()
    {
        if (_fanStatus is not { Available: true } status)
        {
            if (FanModes.Count > 0)
            {
                FanModes = [];
                _curvesKey = "";
                OnPropertyChanged(nameof(HasFanModes));
            }
            return;
        }

        var curves = status.Curves ?? [];
        string key = string.Join('|', curves.Select(c => c.Id + ":" + c.Name));
        if (key != _curvesKey)
        {
            _curvesKey = key;
            _updatingActive = true;
            FanModes = curves
                .Select(c => new ChoiceOption<string?>(c.Name, c.Id, OnFanModeChosen))
                .Prepend(new ChoiceOption<string?>("BIOS", null, OnFanModeChosen))
                .ToArray();
            _activeKey = "\0"; // fuerza a marcar la elegida
            _updatingActive = false;
        }

        // Lo que diga el servicio, salvo justo después de un clic.
        if (DateTime.UtcNow - _lastActiveEdit >= ActiveEditHold && status.ActiveCurveId != _activeKey)
        {
            _activeKey = status.ActiveCurveId;
            _updatingActive = true;
            foreach (var option in FanModes)
                option.IsChecked = option.Value == status.ActiveCurveId;
            _updatingActive = false;
        }

        int followers = status.Channels.Count(c => c.GroupLeader is null && c.Mode == FanMode.Auto && c.LockReason is null);
        FanModeHint = followers switch
        {
            0 => "Ningún ventilador sigue el modo general: elígelo en Ventiladores.",
            1 => "Cambia el modo general: lo sigue 1 ventilador.",
            _ => $"Cambia el modo general: lo siguen {followers} ventiladores.",
        };
        OnPropertyChanged(nameof(HasFanModes));
    }

    private void OnFanModeChosen(ChoiceOption<string?> chosen)
    {
        foreach (var option in FanModes)
            if (option != chosen)
                option.IsChecked = false;
        if (_updatingActive)
            return;
        _lastActiveEdit = DateTime.UtcNow;
        _activeKey = chosen.Value;
        _ = SetActiveAsync(chosen.Value);
    }

    private async Task SetActiveAsync(string? id)
    {
        var result = await FanClient.SetActiveCurveAsync(id);
        _lastActiveEdit = DateTime.UtcNow;
        if (result.Status is not null)
        {
            _fanStatus = result.Status;
            UpdateFanModes();
        }
    }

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
        UpdateFanModes();
        UpdatedText = $"Actualizado cada {snapshot.IntervalMs / 1000.0:0.#} s";

        // Sin gráficas visibles no se pide el historial.
        if (Layout.ShowCharts && LargeCards.Count > 0)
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
