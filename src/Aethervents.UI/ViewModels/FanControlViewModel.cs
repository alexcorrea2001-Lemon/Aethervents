using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>
/// Pantalla Ventiladores: modo general, biblioteca de curvas (las de serie y las propias, como en Fan Control),
/// una tarjeta por ventilador o grupo (placa y gráfica) y los ocultos aparte.
/// </summary>
public sealed partial class FanControlViewModel : ObservableObject
{
    private const int RefreshMs = 1000;
    private static readonly TimeSpan ConflictCheckEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan EditHold = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, FanGroupViewModel> _groups = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _nameDebounce = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private FanStatus? _status;
    private string _layoutKey = "";
    private string? _notice;
    private string? _error;
    private string? _thermal;
    private string? _conflict;
    private DateTime _lastConflictCheck = DateTime.MinValue;
    private bool _showHidden;

    // Modo general
    private string _activeKey = "";
    private string? _activeId;
    private DateTime _lastActiveEdit = DateTime.MinValue;
    private bool _updatingActive;
    private string _activeDescription = "";

    // Biblioteca de curvas
    private string _libraryKey = "";
    private string? _selectedCurveId = "balanced";
    private HashSet<string>? _idsBeforeCreate;
    private bool _updatingCurve;
    private DateTime _lastCurveEdit = DateTime.MinValue;
    private FanCurvePoint[]? _curvePoints;
    private string _curveName = "";
    private FanTempSource _curveSource = FanTempSource.Auto;
    private bool _curveBuiltIn = true;
    private double? _curveTemperature;
    private string _curveTemperatureText = "";
    private IReadOnlyList<CurveChoice> _activeBuiltIn = [];
    private IReadOnlyList<CurveChoice> _activeUser = [];
    private string _followersText = "";
    private IReadOnlyList<ChoiceOption<string>> _builtInOptions = [];
    private IReadOnlyList<ChoiceOption<string>> _userOptions = [];

    public FanControlViewModel()
    {
        ReleaseAllCommand = new RelayCommand(async _ => Apply(await FanClient.ReleaseAllAsync()));
        NewCurveCommand = new RelayCommand(_ => _ = CreateCurveAsync(
            new FanCurveDef("", NextName("Curva"), FanTempSource.Auto, FanCurves.DefaultCustom())));
        DuplicateCurveCommand = new RelayCommand(_ =>
        {
            if (SelectedCurve is { } c)
                _ = CreateCurveAsync(c with { Id = "", Name = NextName(c.Name + " (copia)"), BuiltIn = false });
        });
        NewMixCommand = new RelayCommand(_ => _ = CreateCurveAsync(NewMix()));
        DeleteCurveCommand = new RelayCommand(async _ =>
        {
            // Si se borra, la lista elige otra sola; si no se puede (la usa una mezcla), se queda donde estaba.
            if (SelectedCurve is not { BuiltIn: false } c)
                return;
            var result = await FanClient.DeleteCurveAsync(c.Id);
            Apply(result);
            if (result.Error is null)
                Undo.Show($"Curva «{c.Name}» eliminada", () => _ = RestoreCurveAsync(c.Id));
        });
        RiseOptions =
        [
            new("Al momento", FanRiseDelay.None, OnRiseChosen),
            new("Tras 3 s", FanRiseDelay.Short, OnRiseChosen),
            new("Tras 10 s", FanRiseDelay.Long, OnRiseChosen),
        ];
        FallOptions =
        [
            new("Rápido", FanFallSpeed.Fast, OnFallChosen),
            new("Normal", FanFallSpeed.Normal, OnFallChosen),
            new("Lento", FanFallSpeed.Slow, OnFallChosen),
        ];
        MarginOptions = new[] { 0f, 2f, 5f, 8f }
            .Select(m => new ChoiceOption<float>(m == 0 ? "Sin margen" : $"{m:0} °C", m, OnMarginChosen))
            .ToArray();
        SourceOptions = Enum.GetValues<FanTempSource>()
            .Select(src => new ChoiceOption<FanTempSource>(FanCurves.SourceName(src), src, OnSourceChosen))
            .ToArray();
        _nameDebounce.Tick += (_, _) =>
        {
            _nameDebounce.Stop();
            SaveSelectedCurve();
        };
    }

    public ObservableCollection<FanGroupViewModel> BoardGroups { get; } = [];
    public ObservableCollection<FanGroupViewModel> GpuGroups { get; } = [];
    public ObservableCollection<FanGroupViewModel> HiddenGroups { get; } = [];

    public bool HasGpuGroups => GpuGroups.Count > 0;
    public bool HasHidden => HiddenGroups.Count > 0;
    public string HiddenTitle => $"Ocultos ({HiddenGroups.Count})";

    public bool ShowHidden { get => _showHidden; set => Set(ref _showHidden, value); }

    public RelayCommand ReleaseAllCommand { get; }
    public RelayCommand NewCurveCommand { get; }
    public RelayCommand NewMixCommand { get; }
    public RelayCommand DuplicateCurveCommand { get; }
    public RelayCommand DeleteCurveCommand { get; }

    /// <summary>«Deshacer» tras borrar una curva.</summary>
    public UndoBar Undo { get; } = new();

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) OnPropertyChanged(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public string? Error { get => _error; private set { if (Set(ref _error, value)) OnPropertyChanged(nameof(HasError)); } }
    public bool HasError => Error is not null;

    public string? Thermal { get => _thermal; private set { if (Set(ref _thermal, value)) OnPropertyChanged(nameof(HasThermal)); } }
    public bool HasThermal => Thermal is not null;

    public string? Conflict { get => _conflict; private set { if (Set(ref _conflict, value)) OnPropertyChanged(nameof(HasConflict)); } }
    public bool HasConflict => Conflict is not null;

    // ---------- Modo general ----------

    /// <summary>Fichas de la BIOS y las curvas de serie.</summary>
    public IReadOnlyList<CurveChoice> ActiveBuiltIn { get => _activeBuiltIn; private set => Set(ref _activeBuiltIn, value); }

    /// <summary>Fichas de las curvas propias.</summary>
    public IReadOnlyList<CurveChoice> ActiveUser
    {
        get => _activeUser;
        private set
        {
            if (Set(ref _activeUser, value))
                OnPropertyChanged(nameof(HasActiveUser));
        }
    }

    public bool HasActiveUser => ActiveUser.Count > 0;

    private IEnumerable<CurveChoice> ActiveOptions => ActiveBuiltIn.Concat(ActiveUser);

    private IReadOnlyList<ActiveMenuItem> _activeMenu = [];

    /// <summary>Desplegable del modo general: de serie, tus curvas y la BIOS, con su miniatura.</summary>
    public IReadOnlyList<ActiveMenuItem> ActiveMenu { get => _activeMenu; private set => Set(ref _activeMenu, value); }

    /// <summary>La línea elegida del desplegable (la que está marcada).</summary>
    public ActiveMenuItem? SelectedActiveMenu
    {
        get => _swappingMenu ? null : ActiveMenu.FirstOrDefault(i => i.Choice?.IsChecked == true);
        set
        {
            if (_swappingMenu)
                return;
            if (value?.Choice is { } choice && !choice.IsChecked)
                choice.IsChecked = true;
            else
                OnPropertyChanged(); // un apartado no se puede elegir: se deja la que había
        }
    }

    /// <summary>«Día a día · lo siguen 2 ventiladores».</summary>
    public string ActiveSummary
    {
        get
        {
            string sub = SelectedActiveMenu?.Subtitle ?? "";
            return string.IsNullOrEmpty(sub) ? _followersShort : $"{sub} · {_followersShort}";
        }
    }

    private string _followersShort = "";

    private void BuildActiveMenu()
    {
        var items = new List<ActiveMenuItem> { new("DE SERIE", null, null, null) };
        items.AddRange(ActiveBuiltIn.Where(c => c.Value is not null).Select(c => new ActiveMenuItem(c.Label, c.Subtitle, c.Points, c)));
        if (ActiveUser.Count > 0)
        {
            items.Add(new("TUS CURVAS", null, null, null));
            items.AddRange(ActiveUser.Select(c => new ActiveMenuItem(c.Label, c.Subtitle, c.Points, c)));
        }
        items.Add(new("OTROS", null, null, null));
        items.AddRange(ActiveBuiltIn.Where(c => c.Value is null).Select(c => new ActiveMenuItem(c.Label, c.Subtitle, null, c)));
        // Primero sin selección, luego la lista nueva y al final lo elegido. En otro orden, el desplegable pierde su
        // línea al cambiar la lista, el enlace cree que no ha cambiado nada y se queda en blanco.
        _swappingMenu = true;
        OnPropertyChanged(nameof(SelectedActiveMenu));
        ActiveMenu = items;
        _swappingMenu = false;
        NotifyActiveMenu();
    }

    private bool _swappingMenu;

    private void NotifyActiveMenu()
    {
        OnPropertyChanged(nameof(SelectedActiveMenu));
        OnPropertyChanged(nameof(ActiveSummary));
    }

    // ---------- Pestañas, mosaico y panel de edición ----------

    private bool _showCurves;
    private FanGroupViewModel? _editingGroup;

    /// <summary>Pestaña «Curvas» (editor de curvas) en lugar de los ventiladores.</summary>
    public bool ShowCurves
    {
        get => _showCurves;
        set
        {
            if (Set(ref _showCurves, value))
                OnPropertyChanged(nameof(ShowFans));
        }
    }

    public bool ShowFans
    {
        get => !_showCurves;
        set => ShowCurves = !value;
    }

    /// <summary>Ventiladores visibles en el mosaico (placa y gráfica juntos).</summary>
    public ObservableCollection<FanGroupViewModel> VisibleGroups { get; } = [];

    /// <summary>Hay ventiladores de un chip sin probar: sale el aviso con el enlace para contar cómo va.</summary>
    public bool HasUntested => VisibleGroups.Any(g => g.Untested);

    public const string HardwareReportUrl =
        "https://github.com/alexcorrea2001-Lemon/Aethervents/issues/new?template=mi-hardware.yml";

    public RelayCommand ReportHardwareCommand => _reportHardware ??= new RelayCommand(_ =>
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(HardwareReportUrl) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Sin navegador predeterminado: no se puede abrir el enlace.
        }
    });

    private RelayCommand? _reportHardware;

    /// <summary>El ventilador abierto en el panel lateral, o null.</summary>
    public FanGroupViewModel? EditingGroup
    {
        get => _editingGroup;
        private set
        {
            if (Set(ref _editingGroup, value))
                OnPropertyChanged(nameof(IsDrawerOpen));
        }
    }

    public bool IsDrawerOpen => EditingGroup is not null;

    public RelayCommand CloseDrawerCommand => _closeDrawer ??= new RelayCommand(_ =>
    {
        if (EditingGroup is { } g)
            g.IsEditing = false;
    });

    private RelayCommand? _closeDrawer;

    public RelayCommand ToggleHiddenCommand => _toggleHidden ??= new RelayCommand(_ => ShowHidden = !ShowHidden);

    private RelayCommand? _toggleHidden;

    /// <summary>Solo un ventilador abierto a la vez.</summary>
    public void OnEditingChanged(FanGroupViewModel group, bool editing)
    {
        if (editing)
        {
            if (EditingGroup is { } other && other != group)
                other.IsEditing = false;
            EditingGroup = group;
        }
        else if (EditingGroup == group)
        {
            EditingGroup = null;
        }
    }

    /// <summary>Cuántos ventiladores siguen el modo general.</summary>
    public string FollowersText { get => _followersText; private set => Set(ref _followersText, value); }

    public string ActiveDescription { get => _activeDescription; private set => Set(ref _activeDescription, value); }

    private void OnActiveChosen(CurveChoice chosen)
    {
        foreach (var option in ActiveOptions)
            if (option != chosen)
                option.IsChecked = false;
        _activeId = chosen.Value;
        UpdateActiveDescription();
        NotifyActiveMenu();
        if (_updatingActive)
            return;
        // Mientras el servicio aplica el clic, el sondeo no debe devolver el modo anterior.
        _lastActiveEdit = DateTime.UtcNow;
        _ = SetActiveAsync(chosen.Value);
    }

    private async Task SetActiveAsync(string? id)
    {
        var result = await FanClient.SetActiveCurveAsync(id);
        _lastActiveEdit = DateTime.UtcNow; // la respuesta ya trae el modo nuevo
        Apply(result);
    }

    private void UpdateActiveDescription()
    {
        var curve = Curves.FirstOrDefault(c => c.Id == _activeId);
        ActiveDescription = FanCurves.Description(_activeId)
                            ?? (curve is null ? "" : $"Tu curva «{curve.Name}». {FanCurves.Summary(curve)}");
    }
}
