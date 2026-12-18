using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Alerts;
using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>
/// Inicio: cifras grandes de CPU y GPU con su línea, el modo de los ventiladores, los ventiladores,
/// la memoria y los discos. Pide los datos al servicio solo mientras la vista está en pantalla.
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private const int ChartSeconds = 300;
    private const int MemoryBlocks = 32;
    private static readonly TimeSpan ActiveEditHold = TimeSpan.FromSeconds(3);
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private readonly StatTileViewModel _cpuTemp = new(DashboardLayout.Cpu, "Procesador");
    private readonly StatTileViewModel _gpuTemp = new(DashboardLayout.Gpu, "Tarjeta gráfica");
    private readonly StatTileViewModel _cpuLoad = new(DashboardLayout.Cpu, "Uso del procesador");
    private readonly StatTileViewModel _gpuLoad = new(DashboardLayout.Gpu, "Uso de la gráfica");

    private string? _notice;
    private string _updatedText = "";
    private bool _isCustomizing;
    private string _curvesKey = "";
    private string? _activeKey;
    private bool _updatingActive;
    private DateTime _lastActiveEdit = DateTime.MinValue;
    private IReadOnlyList<CurveChoice> _fanModes = [];
    private string _fanModeHint = "";
    private FanStatus? _fanStatus;
    private IReadOnlyList<FanRowItem> _fans = [];
    private string? _fanHint;
    private string _memoryUsed = "—";
    private string _memoryTotal = "";
    private string _memoryFree = "";
    private IReadOnlyList<bool> _memoryBlocks = [];
    private IReadOnlyList<DriveItem> _drives = [];
    private LightingStatus? _lighting;
    private LightingSettings? _lightingSettings;
    private DateTime _lastLightingEdit = DateTime.MinValue;
    private bool _updatingLighting;
    private string? _lightingNote;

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
        LightingModes = LightingEffects.GeneralModes
            .Select(m => new LightingModeItem(new ChoiceOption<LightingMode>(LightingEffects.ModeName(m), m, OnLightingModeChosen), m switch
            {
                LightingMode.Off => "Apagadas",
                LightingMode.Static => "Color fijo",
                LightingMode.Breathing => "Sube y baja",
                LightingMode.Rainbow => "Todos los colores",
                _ => "Según el calor",
            }))
            .ToArray();
        OpenLightingCommand = new RelayCommand(_ => MainViewModel.Current?.OpenLighting(null));
        OpenFansCommand = new RelayCommand(_ => MainViewModel.Current?.OpenSection("Ventiladores"));
        OpenOpenRgbCommand = new RelayCommand(_ =>
        {
            if (OpenRgbLauncher.FindPath() is { } path)
                OpenRgbLauncher.Launch(path, visible: true);
        });
        ApplyLayout();
    }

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
    public string UpdatedText { get => _updatedText; private set => Set(ref _updatedText, value); }

    // ---------- Personalizar ----------

    public DashboardLayout Layout { get; }
    public RelayCommand CustomizeCommand { get; }
    public RelayCommand ResetLayoutCommand { get; }
    public bool IsCustomizing { get => _isCustomizing; set => Set(ref _isCustomizing, value); }

    /// <summary>Filas del panel «Personalizar», en el orden actual.</summary>
    public ObservableCollection<DashboardCardOption> CardOptionsView { get; } = [];

    /// <summary>C9: «Personalizar» por grupos: cifras grandes (arriba) y tarjetas de abajo.</summary>
    public ObservableCollection<DashboardCardOption> LargeCardOptions { get; } = [];
    public ObservableCollection<DashboardCardOption> SmallCardOptions { get; } = [];

    private List<DashboardCardOption> CardOptions { get; }

    /// <summary>Cifras grandes visibles: primero las temperaturas y luego los usos, en el orden elegido.</summary>
    public ObservableCollection<StatTileViewModel> Tiles { get; } = [];

    private bool _compact;

    /// <summary>Ventana estrecha: las cifras grandes van de dos en dos y la fila de abajo se apila.</summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            if (!Set(ref _compact, value))
                return;
            foreach (var name in new[] { nameof(TileColumns), nameof(ModesColumn), nameof(FansColumn), nameof(SideColumn) })
                OnPropertyChanged(name);
        }
    }

    public int TileColumns => Compact ? Math.Min(2, Math.Max(1, Tiles.Count)) : Math.Max(1, Tiles.Count);
    public bool HasTiles => Tiles.Count > 0;

    public bool ShowFanCards => Layout.IsVisible(DashboardLayout.Fans);
    public bool ShowModesCard => ShowFanCards && Layout.ShowFanQuickControl;
    public bool ShowMemory => Layout.IsVisible(DashboardLayout.Memory);
    public bool ShowStorage => Layout.IsVisible(DashboardLayout.Storage);
    public bool ShowLighting => Layout.IsVisible(DashboardLayout.Lighting);
    public bool ShowSide => ShowMemory || ShowStorage || ShowLighting;

    /// <summary>Memoria y discos, en el orden elegido.</summary>
    public ObservableCollection<DashboardTile> SideCards { get; } = [];

    // Anchos de la fila de abajo: el modo (fijo), los ventiladores y la columna de memoria y discos.
    // En estrecho, el modo y los ventiladores se reparten el ancho y la columna de memoria y discos pasa debajo.
    public GridLength ModesColumn => !ShowModesCard ? new GridLength(0)
        : Compact ? new GridLength(1, GridUnitType.Star) : new GridLength(340);
    public GridLength FansColumn => !ShowFanCards ? new GridLength(0)
        : Compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0.9, GridUnitType.Star);
    public GridLength SideColumn => ShowSide && !Compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    public bool HasBottom => ShowFanCards || ShowSide;
    public bool NothingVisible => !HasTiles && !HasBottom;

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
    }

    private void ApplyLayout()
    {
        if (!CardOptionsView.SequenceEqual(CardOptions))
        {
            CardOptionsView.Clear();
            foreach (var option in CardOptions)
                CardOptionsView.Add(option);
            LargeCardOptions.Clear();
            SmallCardOptions.Clear();
            foreach (var option in CardOptions)
                (option.IsLarge ? LargeCardOptions : SmallCardOptions).Add(option);
        }

        var large = Layout.VisibleIn(large: true);
        var temps = large.Select(id => id == DashboardLayout.Cpu ? _cpuTemp : _gpuTemp);
        var loads = large.Select(id => id == DashboardLayout.Cpu ? _cpuLoad : _gpuLoad);
        SideCards.Clear();
        foreach (var id in Layout.VisibleIn(large: false).Where(id => id != DashboardLayout.Fans))
            SideCards.Add(new DashboardTile(id, this));

        Tiles.Clear();
        foreach (var tile in temps.Concat(loads))
        {
            tile.ShowLine = Layout.ShowCharts;
            Tiles.Add(tile);
        }

        foreach (var name in new[]
                 {
                     nameof(TileColumns), nameof(HasTiles), nameof(ShowFanCards), nameof(ShowModesCard), nameof(ShowMemory),
                     nameof(ShowStorage), nameof(ShowLighting), nameof(ShowSide), nameof(ModesColumn),
                     nameof(FansColumn), nameof(SideColumn), nameof(HasBottom), nameof(NothingVisible), nameof(HasFanModes),
                 })
            OnPropertyChanged(name);
    }
}
