using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>
/// Todos los sensores agrupados por componente, con filtros, y una gráfica de los seleccionados.
/// </summary>
public sealed partial class MonitoringViewModel : ObservableObject
{
    /// <summary>Sensores por gráfica: uno por color de la paleta. Cada gráfica (unidad) reutiliza los mismos colores.</summary>
    public static int MaxPerChart => SensorFormat.SeriesBrushes.Length;

    /// <summary>Lo que había en la gráfica, para recuperarlo al volver a esta pantalla (se crea de nuevo cada vez).</summary>
    private static readonly ChartSelectionMemory s_memory = new();

    private bool _restoring = true;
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
        (Ranges.FirstOrDefault(r => r.Value == s_memory.Seconds) ?? Ranges[1]).IsChecked = true;
        _restoring = false;
        UpdateSelectionHint();
    }

    private void RememberChart()
    {
        if (!_restoring)
            s_memory.Remember(_selected.Select(r => r.Id), _chartSeconds);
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
            if (s_memory.HasState)
                RestoreSelection();
            else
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

            var group = new HardwareGroupViewModel(Aethervents.Core.Sensors.SensorNames.Hardware(hw.Name), KindText(hw.Kind), SectionIcon.Glyph(hw.Kind), hw.Kind);
            foreach (var reading in readings)
            {
                var row = new SensorRowViewModel(reading, hw.Kind, _prefs, OnSelectionChanged, OnRowEdited);
                _rows[row.Id] = row;
                group.Rows.Add(row);
            }
            foreach (var byKind in group.Rows.GroupBy(r => r.Kind))
            {
                var section = new SensorSectionViewModel(SectionTitle(byKind.Key), byKind.Key);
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

    private void RestoreSelection()
    {
        foreach (var id in s_memory.Ids)
            if (_rows.TryGetValue(id, out var row))
                Select(row);
        UpdateSelectionHint();
        _ = RefreshChartAsync();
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
        RememberChart();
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
        _chartHistory = null;
        _chartRequest++;
        UpdateSelectionHint();
        RememberChart();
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
        RememberChart();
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
}
