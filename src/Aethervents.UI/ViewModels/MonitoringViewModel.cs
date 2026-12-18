using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Una gráfica de la zona de abajo: los sensores seleccionados que se miden en la misma unidad.</summary>
/// <param name="SpanSeconds">Tiempo que cubre la gráfica, para decir «hace 2 min» al pasar el ratón.</param>
public sealed record ChartGroup(string Title, string Unit, IReadOnlyList<ChartSeries> Series, IReadOnlyList<SensorRowViewModel> Rows, double Height,
    double SpanSeconds = 0);

/// <summary>Opción de un grupo de botones segmentados (filtro o rango de tiempo).</summary>
public sealed class ChoiceOption<T>(string label, T value, Action<ChoiceOption<T>> onChecked) : ObservableObject
{
    private bool _isChecked;

    public string Label { get; } = label;
    public T Value { get; } = value;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (Set(ref _isChecked, value) && value)
                onChecked(this);
        }
    }
}

/// <summary>
/// Fila de un sensor en la tabla de Monitoring. Se puede editar (nombre, función del ventilador y
/// visibilidad) con el lápiz; los cambios se guardan al cerrar el editor.
/// </summary>
public sealed class SensorRowViewModel : ObservableObject
{
    private readonly SensorPreferencesService _prefs;
    private readonly Action<SensorRowViewModel> _onSelectionChanged;
    private readonly Action<SensorRowViewModel> _onEdited;
    private string _displayName;
    private string _editName;
    private string _value = "—";
    private string _min = "—";
    private string _max = "—";
    private float? _current;
    private Brush? _valueBrush;
    private double _barPercent;
    private Brush? _barBrush;
    private string _avg = "—";
    private IReadOnlyList<float?>? _spark;
    private Brush? _seriesBrush;
    private bool _isSelected;
    private bool _isVisible = true;
    private bool _isDimmed;
    private bool _isEditing;
    private bool _initializing;
    private FanRole _role;

    public SensorRowViewModel(SensorReading reading, HardwareKind hardware, SensorPreferencesService prefs,
        Action<SensorRowViewModel> onSelectionChanged, Action<SensorRowViewModel> onEdited)
    {
        _prefs = prefs;
        _onSelectionChanged = onSelectionChanged;
        _onEdited = onEdited;

        Id = reading.Id;
        Name = reading.Name;
        Kind = reading.Kind;
        Hardware = hardware;
        KindText = SensorFormat.KindName(reading.Kind);
        IsNoise = SensorNaming.IsNoise(hardware, reading.Kind, reading.Name);

        _displayName = prefs.Current.DisplayName(Id, Name, Kind);
        _editName = prefs.Current.Names.TryGetValue(Id, out var custom) ? custom : "";
        _role = prefs.Current.RoleOf(Id);

        ToggleEditCommand = new RelayCommand(_ => IsEditing = !IsEditing);
        if (IsFan)
            RoleOptions = CreateRoleOptions();
    }

    public string Id { get; }
    /// <summary>Nombre original del sensor, tal como lo da el hardware.</summary>
    public string Name { get; }
    public SensorKind Kind { get; }
    public HardwareKind Hardware { get; }
    public string KindText { get; }
    public bool IsNoise { get; }
    public bool IsFan => Kind == SensorKind.Fan;
    public bool HasValue { get; private set; }
    public string OriginalNameText => $"Nombre original: {Name}";
    public RelayCommand ToggleEditCommand { get; }
    public IReadOnlyList<ChoiceOption<FanRole>>? RoleOptions { get; }

    public string DisplayName { get => _displayName; private set => Set(ref _displayName, value); }
    public string Value { get => _value; private set => Set(ref _value, value); }
    public string Min { get => _min; private set => Set(ref _min, value); }
    public string Max { get => _max; private set => Set(ref _max, value); }
    public Brush? ValueBrush { get => _valueBrush; private set => Set(ref _valueBrush, value); }

    /// <summary>Barra fina del Resumen (0–100), según el tipo de sensor.</summary>
    public double BarPercent { get => _barPercent; private set => Set(ref _barPercent, value); }
    public Brush? BarBrush { get => _barBrush; private set => Set(ref _barBrush, value); }
    public bool HasBar => Kind is not (SensorKind.Voltage or SensorKind.Data);

    /// <summary>Media de los últimos 10 minutos (Detalle).</summary>
    public string Avg { get => _avg; private set => Set(ref _avg, value); }

    /// <summary>Valores de los últimos 10 minutos para la línea pequeña (Detalle).</summary>
    public IReadOnlyList<float?>? Spark { get => _spark; private set => Set(ref _spark, value); }

    public void SetHistory(float?[]? values)
    {
        Spark = values;
        var present = values?.Where(v => v is not null).Select(v => v!.Value).ToArray() ?? [];
        Avg = present.Length == 0 ? "—" : SensorFormat.Value(Kind, present.Average());
    }

    /// <summary>Resultado de los filtros de la pantalla.</summary>
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    /// <summary>Oculto por el usuario o por la regla de ruido, pero visible porque «Mostrar ocultos» está activo.</summary>
    public bool IsDimmed { get => _isDimmed; set => Set(ref _isDimmed, value); }

    /// <summary>Color de su línea en la gráfica, o null si no está seleccionado.</summary>
    public Brush? SeriesBrush { get => _seriesBrush; set => Set(ref _seriesBrush, value); }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value))
                _onSelectionChanged(this);
        }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (!Set(ref _isEditing, value))
                return;
            if (!value)
                _prefs.Save();
        }
    }

    /// <summary>Nombre elegido por el usuario. Vacío significa usar el original.</summary>
    public string EditName
    {
        get => _editName;
        set
        {
            if (!Set(ref _editName, value))
                return;
            _prefs.Current.SetName(Id, value);
            _onEdited(this);
        }
    }

    /// <summary>Si el sensor aparece en las listas. Por defecto depende de la regla de ruido.</summary>
    public bool IsShown
    {
        get => _prefs.Current.IsVisible(Id, IsNoise);
        set
        {
            _prefs.Current.SetVisible(Id, value, IsNoise);
            OnPropertyChanged();
            _onEdited(this);
        }
    }

    /// <summary>Explicación breve según la lectura y la función elegida (solo ventiladores).</summary>
    public string? FanHint
    {
        get
        {
            if (!IsFan)
                return null;
            if (_role == FanRole.Pump)
                return "La bomba solo se vigila: Aethervents nunca la controlará.";
            if (_current is > 3000f)
                return "Gira a más de 3.000 RPM: es lo normal en una bomba de refrigeración líquida y poco habitual en un ventilador de caja.";
            if (_current is 0f)
                return "Marca 0 RPM: puede que no haya nada conectado a este cabezal o que el ventilador esté parado.";
            return null;
        }
    }

    public bool HasFanHint => FanHint is not null;

    /// <summary>Cambia la selección sin avisar (para restaurarla o rechazarla).</summary>
    public void SetSelectedSilently(bool value)
    {
        _isSelected = value;
        OnPropertyChanged(nameof(IsSelected));
    }

    /// <summary>Recalcula el nombre mostrado (el control de un ventilador depende del nombre del ventilador).</summary>
    public void RefreshDisplayName() => DisplayName = _prefs.Current.DisplayName(Id, Name, Kind);

    public void Update(SensorReading reading)
    {
        HasValue = reading.Value is not null;
        _current = reading.Value;
        Value = SensorFormat.Value(reading.Kind, reading.Value);
        Min = SensorFormat.Value(reading.Kind, reading.Min);
        Max = SensorFormat.Value(reading.Kind, reading.Max);
        ValueBrush = SensorFormat.LevelBrush(reading, Hardware);
        float v = reading.Value ?? 0;
        BarPercent = Math.Clamp(Kind switch
        {
            SensorKind.Temperature or SensorKind.Load or SensorKind.Control => v,
            SensorKind.Fan => v / Math.Max(reading.Max ?? 0, 3000f) * 100,
            SensorKind.Clock or SensorKind.Power => reading.Max is float max && max > 0 ? v / max * 100 : 0,
            _ => 0,
        }, 0, 100);
        BarBrush = Kind switch
        {
            SensorKind.Temperature => ValueBrush,
            SensorKind.Fan or SensorKind.Control => SensorFormat.SeriesBrushes[2],
            SensorKind.Clock => SensorFormat.SeriesBrushes[5],
            SensorKind.Power => SensorFormat.SeriesBrushes[1],
            _ => (Brush)Application.Current.FindResource("Brush.Accent"),
        };
        if (IsFan)
        {
            OnPropertyChanged(nameof(FanHint));
            OnPropertyChanged(nameof(HasFanHint));
        }
    }

    private IReadOnlyList<ChoiceOption<FanRole>> CreateRoleOptions()
    {
        _initializing = true;
        var options = new List<ChoiceOption<FanRole>>
        {
            new("Sin clasificar", FanRole.Unspecified, OnRoleChosen),
            new("Caja", FanRole.Case, OnRoleChosen),
            new("CPU / radiador", FanRole.Cpu, OnRoleChosen),
            new("Bomba", FanRole.Pump, OnRoleChosen),
            new("Sin conectar", FanRole.Unused, OnRoleChosen),
        };
        foreach (var option in options)
            option.IsChecked = option.Value == _role;
        _initializing = false;
        return options;
    }

    private void OnRoleChosen(ChoiceOption<FanRole> chosen)
    {
        if (_initializing)
            return;

        // Sin GroupName (cada fila es un grupo aparte), la exclusión la hace el ViewModel.
        foreach (var option in RoleOptions!)
            if (option != chosen)
                option.IsChecked = false;

        _role = chosen.Value;
        _prefs.Current.SetRole(Id, _role);
        OnPropertyChanged(nameof(FanHint));
        OnPropertyChanged(nameof(HasFanHint));
        _onEdited(this);
    }
}

/// <summary>Apartado de una lista de sensores: un tipo (Temperaturas, Uso...) o un componente.</summary>
public sealed class SensorSectionViewModel(string title) : ObservableObject
{
    private bool _isVisible = true;

    public string Title { get; } = title;
    public List<SensorRowViewModel> Rows { get; } = [];
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    public void RefreshVisibility() => IsVisible = Rows.Any(r => r.IsVisible);
}

/// <summary>Un componente (CPU, gráfica, placa...): sus sensores, por tipo.</summary>
public sealed class HardwareGroupViewModel(string name, string kindText, string glyph, HardwareKind kind) : ObservableObject
{
    private bool _isVisible = true;
    private bool _isSelected;
    private string _countText = "";

    public string Name { get; } = name;
    public string KindText { get; } = kindText;
    public string Glyph { get; } = glyph;
    public HardwareKind Kind { get; } = kind;
    public ObservableCollection<SensorRowViewModel> Rows { get; } = [];
    public List<SensorSectionViewModel> Sections { get; } = [];
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    /// <summary>Elegido en la lista de la izquierda del Detalle.</summary>
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public string CountText { get => _countText; set => Set(ref _countText, value); }
}

/// <summary>Columna del Resumen: uno o varios componentes, con sus sensores por apartados.</summary>
public sealed class SummaryColumnViewModel(string title, string model, HardwareGroupViewModel? detail) : ObservableObject
{
    private bool _isVisible = true;

    public string Title { get; } = title;
    public string Model { get; } = model;

    /// <summary>Componente que se abre en el Detalle al pulsar el título.</summary>
    public HardwareGroupViewModel? Detail { get; } = detail;
    public List<SensorSectionViewModel> Sections { get; } = [];
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }
}

/// <summary>
/// Todos los sensores agrupados por componente, con filtros, y una gráfica de los seleccionados.
/// </summary>
public sealed class MonitoringViewModel : ObservableObject
{
    /// <summary>Sensores por gráfica: uno por color de la paleta. Cada gráfica (unidad) reutiliza los mismos colores.</summary>
    public static int MaxPerChart => SensorFormat.SeriesBrushes.Length;

    private readonly Dictionary<string, SensorRowViewModel> _rows = new(StringComparer.Ordinal);
    private readonly List<SensorRowViewModel> _selected = [];
    private string _layoutKey = "";
    private bool _firstSnapshot = true;
    private SensorKind? _kindFilter;
    private bool _showEmpty;
    private bool _showHidden;
    private readonly SensorPreferencesService _prefs = SensorPreferencesService.Instance;
    private int _chartSeconds = 300;
    private IReadOnlyList<ChartGroup> _chartGroups = [];
    private bool _compact;
    private string? _notice;
    private string _selectionHint = "";
    private bool _showSummary = true;
    private string _search = "";
    private HardwareGroupViewModel? _selectedGroup;
    private int _historyTick;
    private SensorHistory? _chartHistory;
    private SensorRowViewModel[] _chartRows = [];
    private DateTime _lastChartFetch = DateTime.MinValue;

    public MonitoringViewModel()
    {
        KindFilters =
        [
            new("Todos", null, OnKindFilter),
            new("Temperaturas", SensorKind.Temperature, OnKindFilter),
            new("Ventiladores", SensorKind.Fan, OnKindFilter),
            new("Carga", SensorKind.Load, OnKindFilter),
            new("Consumo", SensorKind.Power, OnKindFilter),
            new("Frecuencias", SensorKind.Clock, OnKindFilter),
            new("Voltajes", SensorKind.Voltage, OnKindFilter),
        ];
        Ranges =
        [
            new("1 min", 60, OnRange),
            new("5 min", 300, OnRange),
            new("10 min", 600, OnRange),
            new("1 h", 3600, OnRange),
            new("24 h", 86400, OnRange),
            new("7 días", 7 * 86400, OnRange),
        ];
        ClearSelectionCommand = new RelayCommand(_ => ClearSelection());
        ExportCommand = new RelayCommand(_ => ExportCsv());
        // Se marcan después de crear las listas: marcar una opción recorre la lista entera.
        KindFilters[0].IsChecked = true;
        Ranges[1].IsChecked = true;
        UpdateSelectionHint();
    }

    public IReadOnlyList<ChoiceOption<SensorKind?>> KindFilters { get; }
    public IReadOnlyList<ChoiceOption<int>> Ranges { get; }
    public ObservableCollection<HardwareGroupViewModel> Groups { get; } = [];

    /// <summary>Columnas del Resumen: procesador, gráfica, placa base, memoria y discos.</summary>
    public ObservableCollection<SummaryColumnViewModel> SummaryColumns { get; } = [];

    public int SummaryColumnCount
    {
        get
        {
            int visible = Math.Max(1, SummaryColumns.Count(c => c.IsVisible));
            return Compact ? Math.Min(2, visible) : visible;
        }
    }

    /// <summary>Ventana estrecha: las columnas del Resumen van de dos en dos para que los nombres se lean.</summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            if (Set(ref _compact, value))
            {
                OnPropertyChanged(nameof(SummaryColumnCount));
                OnPropertyChanged(nameof(AvgColumn));
                OnPropertyChanged(nameof(LineColumn));
            }
        }
    }

    /// <summary>Con la ventana estrecha la tabla del Detalle quita «Media» y la línea de 10 min, para que quepa el nombre.</summary>
    public System.Windows.GridLength AvgColumn => new(Compact ? 0 : 80);
    public System.Windows.GridLength LineColumn => new(Compact ? 0 : 110);

    /// <summary>Vista Resumen (todo a la vista) o Detalle (un componente en tabla).</summary>
    public bool ShowSummary
    {
        get => _showSummary;
        set
        {
            if (Set(ref _showSummary, value))
            {
                OnPropertyChanged(nameof(ShowDetail));
                if (!value)
                    _ = RefreshRowHistoryAsync();
            }
        }
    }

    public bool ShowDetail
    {
        get => !_showSummary;
        set => ShowSummary = !value;
    }

    /// <summary>Componente abierto en el Detalle.</summary>
    public HardwareGroupViewModel? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (value is null || !Set(ref _selectedGroup, value))
                return;
            foreach (var g in Groups)
                g.IsSelected = g == value;
            OnPropertyChanged(nameof(DetailSections));
            _ = RefreshRowHistoryAsync();
        }
    }

    public IReadOnlyList<SensorSectionViewModel> DetailSections => SelectedGroup?.Sections ?? [];

    public RelayCommand SelectGroupCommand => _selectGroup ??= new RelayCommand(p =>
    {
        if (p is HardwareGroupViewModel g)
            SelectedGroup = g;
    });

    private RelayCommand? _selectGroup;

    /// <summary>Desde el Resumen: abre el componente en el Detalle.</summary>
    public RelayCommand OpenDetailCommand => _openDetail ??= new RelayCommand(p =>
    {
        if (p is SummaryColumnViewModel { Detail: { } g })
        {
            SelectedGroup = g;
            ShowSummary = false;
        }
    });

    private RelayCommand? _openDetail;

    /// <summary>Filtra por nombre (el propio o el original).</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value))
                ApplyFilter();
        }
    }
    public ObservableCollection<SensorRowViewModel> Selected { get; } = [];
    public RelayCommand ClearSelectionCommand { get; }

    /// <summary>D2: guarda lo que se ve en la gráfica en un CSV que abre Excel.</summary>
    public RelayCommand ExportCommand { get; }

    public bool ShowEmpty
    {
        get => _showEmpty;
        set
        {
            if (Set(ref _showEmpty, value))
                ApplyFilter();
        }
    }

    public bool ShowHidden
    {
        get => _showHidden;
        set
        {
            if (Set(ref _showHidden, value))
                ApplyFilter();
        }
    }

    /// <summary>Una gráfica por unidad (°C, RPM, V…): no se mezclan magnitudes que no tienen nada que ver.</summary>
    public IReadOnlyList<ChartGroup> ChartGroups { get => _chartGroups; private set => Set(ref _chartGroups, value); }
    public string SelectionHint { get => _selectionHint; private set => Set(ref _selectionHint, value); }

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

    public async Task<int?> RefreshAsync()
    {
        var snapshot = await SensorClient.GetSnapshotAsync();
        if (snapshot is null)
        {
            Notice = App.Connection.IsConnected
                ? App.Connection.Status?.HardwareNote ?? "Buscando el hardware…"
                : "El servicio de Aethervents no está en marcha: no hay datos de sensores. Pulsa «Iniciar servicio», abajo.";
            return null;
        }

        Notice = App.Connection.Status?.HardwareNote;
        ApplySnapshot(snapshot);
        await RefreshChartAsync(force: false);
        // La media y las líneas de la tabla cambian despacio: una de cada dos lecturas.
        if (!ShowSummary && _historyTick++ % 2 == 0)
            await RefreshRowHistoryAsync();
        return snapshot.IntervalMs;
    }

    private void ApplySnapshot(SensorSnapshot snapshot)
    {
        string layoutKey = string.Join('|', snapshot.Sensors.Select(s => s.Id));
        if (layoutKey != _layoutKey)
        {
            Rebuild(snapshot);
            _layoutKey = layoutKey;
        }

        foreach (var reading in snapshot.Sensors)
            if (_rows.TryGetValue(reading.Id, out var row))
                row.Update(reading);

        if (_firstSnapshot)
        {
            _firstSnapshot = false;
            SelectDefaults(snapshot);
        }
        ApplyFilter();
    }

    /// <summary>Recrea la tabla (al arrancar o si aparece o desaparece hardware), conservando la selección.</summary>
    private void Rebuild(SensorSnapshot snapshot)
    {
        var selectedIds = _selected.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        _rows.Clear();
        _selected.Clear();
        Selected.Clear();
        Groups.Clear();
        SummaryColumns.Clear();

        for (int i = 0; i < snapshot.Hardware.Length; i++)
        {
            var hw = snapshot.Hardware[i];
            var readings = snapshot.Sensors
                .Where(s => s.Hw == i)
                .OrderBy(s => s.Kind)
                .ThenBy(s => s.Name, StringComparer.CurrentCulture)
                .ToList();
            if (readings.Count == 0)
                continue;

            var group = new HardwareGroupViewModel(Aethervents.Core.Sensors.SensorNames.Hardware(hw.Name), KindText(hw.Kind), Glyph(hw.Kind), hw.Kind);
            foreach (var reading in readings)
            {
                var row = new SensorRowViewModel(reading, hw.Kind, _prefs, OnSelectionChanged, OnRowEdited);
                _rows[row.Id] = row;
                group.Rows.Add(row);
            }
            foreach (var byKind in group.Rows.GroupBy(r => r.Kind))
            {
                var section = new SensorSectionViewModel(SectionTitle(byKind.Key));
                section.Rows.AddRange(byKind);
                group.Sections.Add(section);
            }
            Groups.Add(group);
        }

        BuildSummary(snapshot);
        string? previous = _selectedGroup?.Name;
        _selectedGroup = null;
        SelectedGroup = Groups.FirstOrDefault(g => g.Name == previous) ?? Groups.FirstOrDefault();

        foreach (var id in selectedIds)
            if (_rows.TryGetValue(id, out var row))
                Select(row);
        UpdateSelectionHint();
    }

    private void SelectDefaults(SensorSnapshot snapshot)
    {
        var summary = SensorSummary.From(snapshot);
        foreach (var reading in new[] { summary.Cpu?.Temperature, summary.Gpu?.Temperature })
            if (reading is not null && _rows.TryGetValue(reading.Id, out var row))
                Select(row);
        UpdateSelectionHint();
    }

    private void OnSelectionChanged(SensorRowViewModel row)
    {
        if (row.IsSelected)
        {
            if (ChartIsFull(row))
            {
                row.SetSelectedSilently(false);
                SelectionHint = $"Cada gráfica admite hasta {MaxPerChart} sensores.";
                return;
            }
            AddToSelection(row);
        }
        else
        {
            _selected.Remove(row);
            Selected.Remove(row);
            row.SeriesBrush = null;
        }
        UpdateSelectionHint();
        _ = RefreshChartAsync();
    }

    private void Select(SensorRowViewModel row)
    {
        if (row.IsSelected || ChartIsFull(row))
            return;
        row.SetSelectedSilently(true);
        AddToSelection(row);
    }

    private void AddToSelection(SensorRowViewModel row)
    {
        // Primer color libre en su gráfica, para que una línea no cambie de color al quitar otra.
        var used = SameChart(row).Select(r => r.SeriesBrush).ToHashSet();
        row.SeriesBrush = SensorFormat.SeriesBrushes.First(b => !used.Contains(b));
        _selected.Add(row);
        Selected.Add(row);
    }

    private IEnumerable<SensorRowViewModel> SameChart(SensorRowViewModel row) =>
        _selected.Where(r => r != row && ChartGroupKey(r.Kind) == ChartGroupKey(row.Kind));

    private bool ChartIsFull(SensorRowViewModel row) => SameChart(row).Count() >= MaxPerChart;

    private void ClearSelection()
    {
        foreach (var row in _selected)
        {
            row.SetSelectedSilently(false);
            row.SeriesBrush = null;
        }
        _selected.Clear();
        Selected.Clear();
        ChartGroups = [];
        UpdateSelectionHint();
    }

    /// <summary>La gráfica solo se muestra cuando hay algún sensor elegido.</summary>
    public bool HasSelection => _selected.Count > 0;

    private void UpdateSelectionHint()
    {
        OnPropertyChanged(nameof(HasSelection));
        SelectionHint = _selected.Count == 0
            ? "Pulsa un sensor de la lista para verlo en la gráfica."
            : $"{_selected.Count} sensores en la gráfica · pulsa uno para quitarlo.";
    }

    /// <param name="force">Si no, los rangos largos (del disco, por tramos de minutos) solo se piden cada 30 s.</param>
    private async Task RefreshChartAsync(bool force = true)
    {
        if (_selected.Count == 0)
        {
            ChartGroups = [];
            _chartHistory = null;
            return;
        }
        if (!force && _chartSeconds > 600 && DateTime.UtcNow - _lastChartFetch < TimeSpan.FromSeconds(30))
            return;
        _lastChartFetch = DateTime.UtcNow;

        var rows = _selected.ToArray();
        var history = await SensorClient.GetHistoryAsync(rows.Select(r => r.Id).ToArray(), _chartSeconds);
        if (history is null)
            return;
        _chartHistory = history;
        _chartRows = rows;

        var drawn = rows
            .Select(r => (row: r, series: history.Series.FirstOrDefault(s => s.SensorId == r.Id)))
            .Where(x => x.series is not null && x.row.SeriesBrush is not null)
            .Select(x => (x.row.Kind, x.row, Series: new ChartSeries(x.series!.Values, x.row.SeriesBrush!, x.row.Name)))
            .ToArray();

        // Una gráfica por unidad: uso y control comparten el %, el resto va cada uno con su escala.
        var groups = drawn
            .GroupBy(d => ChartGroupKey(d.Kind))
            .OrderBy(g => g.Key)
            .ToArray();
        ChartGroups = groups
            .Select(g => new ChartGroup(ChartGroupTitle(g.First().Kind), ChartGroupUnit(g.First().Kind),
                g.Select(d => d.Series).ToArray(), g.Select(d => d.row).ToArray(), groups.Length == 1 ? 150 : 110, _chartSeconds))
            .ToArray();
    }

    private void ExportCsv()
    {
        if (_chartHistory is not { } history || history.Series.Length == 0)
            return;
        var names = history.Series
            .Select(s => _chartRows.FirstOrDefault(r => r.Id == s.SensorId) is { } r ? $"{r.Name} ({UnitName(r.Kind)})".Replace(" ()", "") : s.SensorId)
            .ToArray();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Aethervents {DateTime.Now:yyyy-MM-dd HH-mm}.csv",
            Filter = "Archivo CSV (Excel)|*.csv",
            DefaultExt = ".csv",
        };
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            File.WriteAllText(dialog.FileName,
                HistoryCsv.Build(history, names, System.Globalization.CultureInfo.CurrentCulture, TimeZoneInfo.Local),
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("No se pudo guardar el archivo: " + ex.Message, "Exportar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string UnitName(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "°C",
        SensorKind.Fan => "RPM",
        SensorKind.Load or SensorKind.Control => "%",
        SensorKind.Clock => "MHz",
        SensorKind.Power => "W",
        SensorKind.Voltage => "V",
        SensorKind.Data => "GB",
        _ => "",
    };

    /// <summary>Orden y agrupación de las gráficas: mismas unidades juntas.</summary>
    private static int ChartGroupKey(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => 0,
        SensorKind.Fan => 1,
        SensorKind.Load or SensorKind.Control => 2,
        SensorKind.Clock => 3,
        SensorKind.Power => 4,
        SensorKind.Voltage => 5,
        SensorKind.Data => 6,
        _ => 7,
    };

    private static string ChartGroupTitle(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "Temperaturas (°C)",
        SensorKind.Fan => "Ventiladores (RPM)",
        SensorKind.Load or SensorKind.Control => "Uso y control (%)",
        SensorKind.Clock => "Relojes (MHz)",
        SensorKind.Power => "Potencia (W)",
        SensorKind.Voltage => "Voltajes (V)",
        SensorKind.Data => "Datos (GB)",
        _ => "Otros",
    };

    private static string ChartGroupUnit(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "°",
        SensorKind.Load or SensorKind.Control => "%",
        _ => "",
    };

    /// <summary>Un cambio de nombre, función o visibilidad: se refresca la lista (los controles toman el nombre de su ventilador).</summary>
    private void OnRowEdited(SensorRowViewModel edited)
    {
        foreach (var row in _rows.Values)
            row.RefreshDisplayName();
        ApplyFilter();
    }

    private void OnKindFilter(ChoiceOption<SensorKind?> option)
    {
        foreach (var o in KindFilters)
            if (o != option)
                o.IsChecked = false;
        _kindFilter = option.Value;
        ApplyFilter();
    }

    private void OnRange(ChoiceOption<int> option)
    {
        foreach (var o in Ranges)
            if (o != option)
                o.IsChecked = false;
        _chartSeconds = option.Value;
        _ = RefreshChartAsync();
    }

    private void ApplyFilter()
    {
        foreach (var group in Groups)
        {
            bool any = false;
            foreach (var row in group.Rows)
            {
                bool shown = row.IsShown;
                row.IsDimmed = !shown;
                row.IsVisible = (_kindFilter is null || row.Kind == _kindFilter)
                                && (_showEmpty || row.HasValue)
                                && (shown || _showHidden)
                                && (string.IsNullOrWhiteSpace(_search)
                                    || row.DisplayName.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase)
                                    || row.Name.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase));
                any |= row.IsVisible;
            }
            group.IsVisible = any;
            foreach (var section in group.Sections)
                section.RefreshVisibility();
            group.CountText = group.Rows.Count(r => r.IsVisible).ToString();
        }
        foreach (var column in SummaryColumns)
        {
            foreach (var section in column.Sections)
                section.RefreshVisibility();
            column.IsVisible = column.Sections.Any(sec => sec.IsVisible);
        }
        OnPropertyChanged(nameof(SummaryColumnCount));
    }

    /// <summary>
    /// Columnas del Resumen: CPU y gráficas una por una; placa base con su chip de sensores; memoria y discos juntos
    /// (un apartado por componente).
    /// </summary>
    private void BuildSummary(SensorSnapshot snapshot)
    {
        SummaryColumn? board = null, storage = null;
        var columns = new List<SummaryColumn>();
        foreach (var group in Groups)
        {
            switch (group.Kind)
            {
                case HardwareKind.Cpu:
                case HardwareKind.Gpu:
                    columns.Add(new SummaryColumn(group.KindText, group.Name, group, [group], BySection: true));
                    break;
                case HardwareKind.Memory:
                case HardwareKind.Storage:
                    storage ??= new SummaryColumn("Memoria y discos", "", group, [], BySection: false);
                    storage.Groups.Add(group);
                    break;
                default:
                    board ??= new SummaryColumn("Placa base", group.Name, group, [], BySection: true);
                    board.Groups.Add(group);
                    break;
            }
        }
        if (board is not null)
            columns.Add(board);
        if (storage is not null)
            columns.Add(storage);

        foreach (var col in columns)
        {
            string model = col.Model;
            if (string.IsNullOrEmpty(model))
            {
                int memory = col.Groups.Count(g => g.Kind == HardwareKind.Memory) > 0 ? 1 : 0;
                int drives = col.Groups.Count(g => g.Kind == HardwareKind.Storage);
                model = drives == 1 ? "1 disco" : $"{drives} discos";
                _ = memory;
            }
            var vm = new SummaryColumnViewModel(col.Title, model, col.Detail);
            if (col.BySection)
            {
                foreach (var byKind in col.Groups.SelectMany(g => g.Rows).GroupBy(r => r.Kind).OrderBy(g => g.Key))
                {
                    var section = new SensorSectionViewModel(SectionTitle(byKind.Key));
                    section.Rows.AddRange(byKind);
                    vm.Sections.Add(section);
                }
            }
            else
            {
                foreach (var g in col.Groups)
                {
                    var section = new SensorSectionViewModel(g.Name.ToUpperInvariant());
                    section.Rows.AddRange(g.Rows);
                    vm.Sections.Add(section);
                }
            }
            SummaryColumns.Add(vm);
        }
        OnPropertyChanged(nameof(SummaryColumnCount));
    }

    private sealed record SummaryColumn(string Title, string Model, HardwareGroupViewModel? Detail,
        List<HardwareGroupViewModel> Groups, bool BySection);

    /// <summary>Media y línea de 10 minutos de los sensores visibles del componente abierto en el Detalle.</summary>
    private async Task RefreshRowHistoryAsync()
    {
        if (ShowSummary || SelectedGroup is not { } group)
            return;
        var rows = group.Rows.Where(r => r.IsVisible).Take(48).ToArray();
        foreach (var chunk in rows.Chunk(SensorHistoryBuffer.MaxSensorsPerRequest))
        {
            var history = await SensorClient.GetHistoryAsync(chunk.Select(r => r.Id).ToArray(), 600);
            if (history is null)
                return;
            foreach (var row in chunk)
                row.SetHistory(history.Series.FirstOrDefault(x => x.SensorId == row.Id)?.Values);
        }
    }

    private static string SectionTitle(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "TEMPERATURAS",
        SensorKind.Load => "USO",
        SensorKind.Clock => "RELOJ",
        SensorKind.Power => "POTENCIA",
        SensorKind.Voltage => "VOLTAJES",
        SensorKind.Fan => "VENTILADORES",
        SensorKind.Control => "CONTROL DE VENTILADORES",
        SensorKind.Data => "DATOS",
        _ => "OTROS",
    };

    private static string KindText(HardwareKind kind) => kind switch
    {
        HardwareKind.Cpu => "Procesador",
        HardwareKind.Gpu => "Tarjeta gráfica",
        HardwareKind.Memory => "Memoria",
        HardwareKind.Motherboard => "Placa base",
        HardwareKind.SuperIo => "Chip de sensores de la placa",
        HardwareKind.Storage => "Almacenamiento",
        HardwareKind.Cooler => "Refrigeración líquida",
        _ => "Otro",
    };

    private static string Glyph(HardwareKind kind) => kind switch
    {
        HardwareKind.Cpu => "",
        HardwareKind.Gpu => "",
        HardwareKind.Memory => "",
        HardwareKind.Motherboard or HardwareKind.SuperIo => "",
        HardwareKind.Storage => "",
        _ => "",
    };
}
