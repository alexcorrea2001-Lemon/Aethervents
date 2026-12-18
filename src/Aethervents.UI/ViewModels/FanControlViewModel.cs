using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Opción de «Unir con…»: el canal que mandará en el grupo.</summary>
public sealed record JoinOption(string LeaderId, string Label);

/// <summary>
/// Qué sigue un ventilador, en su desplegable: el modo general, una curva concreta, un porcentaje fijo o la BIOS.
/// </summary>
/// <param name="IsHeader">Título de apartado («De serie», «Tus curvas»…): no se puede elegir.</param>
/// <param name="Indented">Opción dentro de un apartado (se dibuja con sangría).</param>
public sealed record FollowOption(FanMode Mode, string? CurveId, string Label, bool IsHeader = false, bool Indented = false)
{
    public override string ToString() => Label;

    public static FollowOption Header(string title) => new(FanMode.Bios, null, title, IsHeader: true);
}

/// <summary>
/// Ficha del modo general: nombre, texto corto y miniatura de la curva. Sin puntos es la BIOS.
/// </summary>
public sealed class CurveChoice(string label, string? value, string subtitle, FanCurvePoint[]? points,
    Action<CurveChoice> onChecked) : ObservableObject
{
    private bool _isChecked;

    public string Label { get; } = label;
    public string? Value { get; } = value;
    public string Subtitle { get; } = subtitle;
    public FanCurvePoint[]? Points { get; } = points;

    /// <summary>Icono de la opción en el Inicio.</summary>
    public string Icon => Value switch
    {
        null => "\uE964",
        "silent" => "\uE708",
        "balanced" => "\uE9E9",
        "performance" => "\uE7FC",
        "max" => "\uE945",
        _ => "\uE9D9",
    };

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

/// <summary>Línea del desplegable del modo general: un apartado (sin curva) o una opción.</summary>
public sealed record ActiveMenuItem(string Label, string? Subtitle, IReadOnlyList<FanCurvePoint>? Points, CurveChoice? Choice)
{
    public bool IsHeader => Choice is null;
    public bool HasCurve => Points is { Count: > 0 };
    public bool Indented => Choice is not null;
}

/// <summary>Un ventilador unido a otro, con su botón para separarlo.</summary>
public sealed record GroupMemberItem(string ControlId, string Name, RelayCommand SeparateCommand);

/// <summary>
/// Una tarjeta de Ventiladores: un canal, o un grupo de canales unidos (el que manda y los unidos).
/// La interfaz solo pide cosas: el servicio decide y aplica las protecciones.
/// Mientras el usuario mueve el deslizador, el sondeo no le pisa el valor.
/// </summary>
public sealed class FanGroupViewModel : ObservableObject
{
    private static readonly TimeSpan UserEditHold = TimeSpan.FromSeconds(2);

    private readonly FanControlViewModel _owner;
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _updating;
    private DateTime _lastUserEdit = DateTime.MinValue;

    private string _name = "";
    private string _rpmText = "—";
    private string _rpmUnit = "";
    private double _dutyPercent;
    private string _dutyText = "—";
    private string _stateText = "";
    private string? _membersText;
    private FanMode _mode = FanMode.Auto;
    private IReadOnlyList<FollowOption> _followOptions = [];
    private FollowOption? _selectedFollow;
    private double _manualDuty = 60;
    private string? _lockReason;
    private string? _warning;
    private int? _identifyLeft;
    private bool _hasRpm;
    private bool _isEditing;
    private string _editName = "";
    private IReadOnlyList<JoinOption> _joinOptions = [];
    private IReadOnlyList<GroupMemberItem> _members = [];

    public FanGroupViewModel(FanControlViewModel owner, FanChannelInfo leader)
    {
        _owner = owner;
        ControlId = leader.ControlId;
        FanId = leader.FanId;
        OriginalName = leader.Name;
        ChipId = leader.ChipId;
        IsGpu = leader.IsGpu;
        NameKey = FanId ?? ControlId;
        _editName = Prefs.Names.TryGetValue(NameKey, out var custom) ? custom : "";

        IdentifyCommand = new RelayCommand(_ => _ = _owner.IdentifyAsync(this), _ => !IsLocked && IdentifyLeft is null);
        UnlockPumpCommand = new RelayCommand(_ => _ = _owner.UnlockPumpAsync(this), _ => IsLocked && !IsGpu);
        ToggleEditCommand = new RelayCommand(_ => IsEditing = !IsEditing);
        JoinCommand = new RelayCommand(p =>
        {
            if (p is string leaderId)
            {
                IsEditing = false;
                _ = _owner.JoinAsync(ControlId, leaderId);
            }
        });
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await _owner.SetAsync(this, FanMode.Manual, (float)ManualDuty, null);
        };
    }

    private static SensorPreferences Prefs => SensorPreferencesService.Instance.Current;

    public string ControlId { get; }
    public string? FanId { get; }
    public string OriginalName { get; }
    public string? ChipId { get; }
    public bool IsGpu { get; }

    /// <summary>Chip que no se ha probado con Aethervents: lleva la etiqueta «No probado».</summary>
    public bool Untested => !FanChips.IsTested(ChipId);

    /// <summary>Clave del nombre propio: la del sensor de RPM, para que el nombre sea el mismo en todas las pantallas.</summary>
    public string NameKey { get; }

    /// <summary>Clave de visibilidad en Ventiladores (distinta de la de Monitorización).</summary>
    public string VisibilityKey => FanVisibility.Key(ControlId);

    public RelayCommand IdentifyCommand { get; }

    /// <summary>«No es una bomba»: desbloquea un canal marcado como bomba por error (tras confirmarlo).</summary>
    public RelayCommand UnlockPumpCommand { get; }

    /// <summary>Se ofrece en los canales de la placa bloqueados que no giran como una bomba ahora mismo.</summary>
    public bool CanUnlockPump => IsLocked && !IsGpu;
    public RelayCommand ToggleEditCommand { get; }

    /// <summary>Une este ventilador al que se pasa como parámetro (el que mandará).</summary>
    public RelayCommand JoinCommand { get; }

    /// <summary>Se oculta solo: canal de la placa que nunca ha girado (nada conectado).</summary>
    public bool AutoHidden { get; private set; }

    public bool IsHidden => !Prefs.IsVisible(VisibilityKey, AutoHidden);

    public string Name { get => _name; private set => Set(ref _name, value); }
    /// <summary>Las RPM (de todos los del grupo), o «Sin sensor» / «Parado» (ver <see cref="FanRpmText"/>).</summary>
    public string RpmText { get => _rpmText; private set => Set(ref _rpmText, value); }

    /// <summary>«RPM» bajo la cifra; vacío si no hay cifra.</summary>
    public string RpmUnit { get => _rpmUnit; private set => Set(ref _rpmUnit, value); }

    /// <summary>Velocidad actual (0–100) para la barra fina bajo el nombre.</summary>
    public double DutyPercent { get => _dutyPercent; private set => Set(ref _dutyPercent, value); }
    public string DutyText { get => _dutyText; private set => Set(ref _dutyText, value); }
    public string StateText { get => _stateText; private set => Set(ref _stateText, value); }

    /// <summary>«Unido: Fan #3», o null si va solo.</summary>
    public string? MembersText
    {
        get => _membersText;
        private set
        {
            if (Set(ref _membersText, value))
            {
                OnPropertyChanged(nameof(HasMembers));
                OnPropertyChanged(nameof(SubText));
            }
        }
    }

    public bool HasMembers => MembersText is not null;

    /// <summary>Opciones del desplegable «Sigue».</summary>
    public IReadOnlyList<FollowOption> FollowOptions { get => _followOptions; private set => Set(ref _followOptions, value); }

    /// <summary>Lo que sigue ahora. Al cambiarlo el usuario, se envía al servicio.</summary>
    public FollowOption? SelectedFollow
    {
        get => _selectedFollow;
        set
        {
            // Los títulos de apartado no se pueden elegir.
            if (value is null || value.IsHeader)
            {
                OnPropertyChanged();
                return;
            }
            if (!Set(ref _selectedFollow, value))
                return;
            _mode = value.Mode;
            OnPropertyChanged(nameof(IsManual));
            OnPropertyChanged(nameof(ShowManualRow));
            if (!_updating)
            {
                _lastUserEdit = DateTime.UtcNow;
                _ = _owner.SetAsync(this, value.Mode, value.Mode == FanMode.Manual ? (float)ManualDuty : null, value.CurveId);
            }
        }
    }

    public bool IsManual => _mode == FanMode.Manual;

    /// <summary>La barra de velocidad fija solo aparece en Manual.</summary>
    public bool ShowManualRow => IsManual && ShowFollow;

    public double ManualDuty
    {
        get => _manualDuty;
        set
        {
            if (!Set(ref _manualDuty, Math.Round(value)))
                return;
            OnPropertyChanged(nameof(ManualDutyText));
            if (!_updating && IsManual)
            {
                _lastUserEdit = DateTime.UtcNow;
                _debounce.Stop();
                _debounce.Start();
            }
        }
    }

    public string ManualDutyText => $"{ManualDuty:0} %";
    public double MinDuty => FanLimits.MinDuty;
    public double MaxDuty => FanLimits.MaxDuty;

    public string? LockReason
    {
        get => _lockReason;
        private set
        {
            if (Set(ref _lockReason, value))
            {
                OnPropertyChanged(nameof(IsLocked));
                OnPropertyChanged(nameof(SubText));
                OnPropertyChanged(nameof(LockSummary));
                OnPropertyChanged(nameof(CanUnlockPump));
                OnPropertyChanged(nameof(ShowControls));
                OnPropertyChanged(nameof(ShowFollow));
                OnPropertyChanged(nameof(ShowProtected));
                OnPropertyChanged(nameof(ShowManualRow));
                OnPropertyChanged(nameof(CanControl));
                OnPropertyChanged(nameof(CanJoin));
            }
        }
    }

    public bool IsLocked => LockReason is not null;

    private bool _isEmpty;

    /// <summary>Conector sin nada enchufado: sin porcentaje, sin desplegable y sin «Protegida».</summary>
    public bool IsEmpty
    {
        get => _isEmpty;
        private set
        {
            if (Set(ref _isEmpty, value))
            {
                OnPropertyChanged(nameof(ShowFollow));
                OnPropertyChanged(nameof(ShowProtected));
                OnPropertyChanged(nameof(SubText));
            }
        }
    }

    public bool ShowFollow => ShowControls && !IsEmpty;
    public bool ShowProtected => IsLocked && !IsEmpty;

    /// <summary>Resumen corto del bloqueo, para la línea bajo el nombre. El motivo completo va en la etiqueta.</summary>
    public string LockSummary => LockReason?.Contains("sin lectura", StringComparison.OrdinalIgnoreCase) == true
        ? "Sin ventilador o bomba sin sensor · solo se vigila"
        : "Bomba de refrigeración líquida · solo se vigila";

    /// <summary>Los controles se ocultan en los canales bloqueados (bombas): solo se ve el aviso.</summary>
    public bool ShowControls => !IsLocked;

    /// <summary>Auto y Manual solo con lectura de RPM: sin ella no se puede vigilar el ventilador.</summary>
    public bool CanControl => !IsLocked && _hasRpm;

    public string? Warning
    {
        get => _warning;
        private set
        {
            if (Set(ref _warning, value))
                OnPropertyChanged(nameof(HasWarning));
        }
    }

    public bool HasWarning => Warning is not null;

    public int? IdentifyLeft
    {
        get => _identifyLeft;
        private set
        {
            if (Set(ref _identifyLeft, value))
            {
                OnPropertyChanged(nameof(IdentifyText));
                OnPropertyChanged(nameof(IsIdentifying));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string IdentifyText => IdentifyLeft is { } s ? $"Girando… {s} s" : "Identificar";

    /// <summary>Mientras gira al 100 % para identificarlo, se avisa en la tarjeta (el botón está en el lápiz).</summary>
    public bool IsIdentifying => IdentifyLeft is not null;

    // ---------- Editor de la tarjeta ----------

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (!Set(ref _isEditing, value))
                return;
            if (!value)
                SensorPreferencesService.Instance.Save();
            _owner.OnEditingChanged(this, value);
        }
    }

    /// <summary>Nombre propio. Vacío: el original. Se ve igual en Inicio, Monitorización y Ventiladores.</summary>
    public string EditName
    {
        get => _editName;
        set
        {
            if (!Set(ref _editName, value))
                return;
            Prefs.SetName(NameKey, value);
            Name = DisplayName();
        }
    }

    public string OriginalNameText => $"Nombre original: {OriginalName}";

    /// <summary>Línea bajo el nombre en el mosaico: dónde está, con quién va unido o que solo se vigila.</summary>
    public string SubText => IsEmpty ? "Placa base · conector vacío"
        : IsLocked ? (IsGpu ? "Gráfica" : "Placa base") + " · solo vigilancia"
        : HasMembers ? MembersText ?? ""
        : IsGpu ? "Tarjeta gráfica" : "Placa base";

    public bool IsShown
    {
        get => !IsHidden;
        set
        {
            Prefs.SetVisible(VisibilityKey, value, AutoHidden);
            SensorPreferencesService.Instance.Save();
            OnPropertyChanged();
            _owner.Relayout();
        }
    }

    public string ShownHint => AutoHidden
        ? "No ha girado desde que arrancó el servicio: por eso se oculta solo. Puedes mostrarlo igualmente."
        : "Si lo ocultas, pasa a la sección «Ocultos» de abajo y desaparece del Inicio.";

    /// <summary>Con quién se puede unir: otros ventiladores del mismo sitio que no estén ya unidos ni bloqueados.</summary>
    public IReadOnlyList<JoinOption> JoinOptions
    {
        get => _joinOptions;
        private set
        {
            if (Set(ref _joinOptions, value))
                OnPropertyChanged(nameof(CanJoin));
        }
    }

    /// <summary>Solo se puede unir un ventilador que no tenga otros unidos, no esté bloqueado y tenga con quién.</summary>
    public bool CanJoin => !IsLocked && !HasMembers && JoinOptions.Count > 0;

    public IReadOnlyList<GroupMemberItem> Members { get => _members; private set => Set(ref _members, value); }

    public void Update(FanChannelInfo leader, IReadOnlyList<FanChannelInfo> members, IReadOnlyList<FanChannelInfo> all,
        IReadOnlyList<FollowOption> followOptions)
    {
        AutoHidden = FanVisibility.AutoHidden(leader, members);
        Name = DisplayName();

        // RPM de todos los ventiladores del grupo.
        var rpms = members.Prepend(leader).Select(c => c.Rpm).ToArray();
        _hasRpm = leader.Rpm is not null;
        OnPropertyChanged(nameof(CanControl));
        var rpm = FanRpmText.For(rpms, leader.Duty, leader.IsGpu || members.Prepend(leader).Any(c => c.EverSpun));
        RpmText = rpm.Text;
        RpmUnit = rpm.Unit;

        // Sin ventilador no tiene sentido enseñar el porcentaje que la placa manda al conector vacío.
        IsEmpty = rpm.NoFan;
        DutyText = rpm.NoFan ? "—" : leader.Duty is { } duty ? $"{duty:0} %" : "—";
        DutyPercent = rpm.NoFan ? 0 : leader.Duty ?? 0;
        StateText = leader.LockReason is not null ? "Solo vigilancia"
            : rpm.NoFan ? "Nada conectado"
            : rpm.NotSpinning ? $"no gira con el {leader.Duty:0} %"
            : leader.Target is { } target
                ? leader.Duty is { } d && !FanLimits.Reached(d, target)
                    ? $"{(target > d ? "subiendo" : "bajando")} al {target:0} %"
                    : "lo controla Aethervents"
                : "lo controla la BIOS";
        LockReason = leader.LockReason;
        Warning = leader.Warning ?? members.Select(m => m.Warning).FirstOrDefault(w => w is not null);
        IdentifyLeft = leader.IdentifySecondsLeft;

        MembersText = members.Count == 0 ? null
            : "Unido con " + string.Join(", ", members.Select(NameOf));
        // Solo se recrea la lista si cambia, para no redibujarla cada segundo.
        if (!members.Select(m => (m.ControlId, NameOf(m))).SequenceEqual(Members.Select(m => (m.ControlId, m.Name))))
        {
            Members = members
                .Select(m => new GroupMemberItem(m.ControlId, NameOf(m),
                    new RelayCommand(_ => _ = _owner.JoinAsync(m.ControlId, null))))
                .ToArray();
        }

        var options = all
            .Where(c => c.ControlId != ControlId && c.ChipId == ChipId && c.LockReason is null && c.GroupLeader is null)
            .Select(c => new JoinOption(c.ControlId, NameOf(c)))
            .ToArray();
        if (!options.SequenceEqual(JoinOptions))
            JoinOptions = options;

        _updating = true;
        try
        {
            if (!followOptions.SequenceEqual(FollowOptions))
                FollowOptions = followOptions;

            // No pisar lo que el usuario acaba de tocar mientras su orden llega al servicio.
            if (DateTime.UtcNow - _lastUserEdit >= UserEditHold && !_debounce.IsEnabled)
            {
                string? curveId = leader.Mode == FanMode.Curve ? leader.CurveId : null;
                SelectedFollow = FollowOptions.FirstOrDefault(o => !o.IsHeader && o.Mode == leader.Mode && o.CurveId == curveId)
                                 ?? FollowOptions.FirstOrDefault(o => !o.IsHeader);
                ManualDuty = leader.ManualDuty;
            }
            else if (SelectedFollow is { } current && !FollowOptions.Contains(current))
            {
                SelectedFollow = FollowOptions.FirstOrDefault(o => !o.IsHeader && o.Mode == current.Mode && o.CurveId == current.CurveId);
            }
        }
        finally
        {
            _updating = false;
        }
        OnPropertyChanged(nameof(CanJoin));
        OnPropertyChanged(nameof(IsShown));
        OnPropertyChanged(nameof(ShownHint));
    }

    private string DisplayName() => Prefs.DisplayName(NameKey, OriginalName, SensorKind.Fan);

    private static string NameOf(FanChannelInfo info) =>
        Prefs.DisplayName(info.FanId ?? info.ControlId, info.Name, SensorKind.Fan);
}

/// <summary>
/// Pantalla Ventiladores: modo general, biblioteca de curvas (las de serie y las propias, como en Fan Control),
/// una tarjeta por ventilador o grupo (placa y gráfica) y los ocultos aparte.
/// </summary>
public sealed class FanControlViewModel : ObservableObject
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
        DeleteCurveCommand = new RelayCommand(async _ =>
        {
            if (SelectedCurve is { BuiltIn: false } c)
            {
                _selectedCurveId = "balanced";
                Apply(await FanClient.DeleteCurveAsync(c.Id));
            }
        });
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
    public RelayCommand DuplicateCurveCommand { get; }
    public RelayCommand DeleteCurveCommand { get; }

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
        get => ActiveMenu.FirstOrDefault(i => i.Choice?.IsChecked == true);
        set
        {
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
        ActiveMenu = items;
        NotifyActiveMenu();
    }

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
                            ?? (curve is null ? "" : $"Tu curva «{curve.Name}». {FanCurves.SourceDescription(curve.Source)}");
    }

    // ---------- Biblioteca de curvas ----------

    private FanCurveDef[] Curves => _status?.Curves ?? [.. FanCurves.BuiltIns];

    private FanCurveDef? SelectedCurve => Curves.FirstOrDefault(c => c.Id == _selectedCurveId);

    /// <summary>Pestañas de las curvas de serie.</summary>
    public IReadOnlyList<ChoiceOption<string>> BuiltInOptions { get => _builtInOptions; private set => Set(ref _builtInOptions, value); }

    /// <summary>Pestañas de las curvas propias.</summary>
    public IReadOnlyList<ChoiceOption<string>> UserOptions
    {
        get => _userOptions;
        private set
        {
            if (Set(ref _userOptions, value))
                OnPropertyChanged(nameof(HasUserCurves));
        }
    }

    public bool HasUserCurves => UserOptions.Count > 0;

    private IEnumerable<ChoiceOption<string>> CurveOptions => BuiltInOptions.Concat(UserOptions);

    /// <summary>Qué hace la curva de serie elegida.</summary>
    public string? CurveDescription => _curveBuiltIn
        ? $"{FanCurves.Description(_selectedCurveId)} Los ventiladores de la gráfica reaccionan a la GPU; los demás, a la temperatura más alta entre CPU y GPU."
        : null;

    public IReadOnlyList<ChoiceOption<FanTempSource>> SourceOptions { get; }

    public bool CurveIsEditable => !_curveBuiltIn;

    public string CurveName
    {
        get => _curveName;
        set
        {
            if (!Set(ref _curveName, value) || _updatingCurve || _curveBuiltIn)
                return;
            _lastCurveEdit = DateTime.UtcNow;
            _nameDebounce.Stop();
            _nameDebounce.Start();
        }
    }

    public string CurveSourceText => FanCurves.SourceDescription(_curveSource);

    public string CurveHint => _curveBuiltIn
        ? "Las curvas de serie no se pueden cambiar. Pulsa «Duplicar» para crear tu versión y editarla."
        : "Arrastra los puntos. Doble clic en un hueco añade un punto; clic derecho en un punto lo quita. Nunca baja del 20 %; si un ventilador se para a tan poca velocidad, vuelve a la BIOS y te avisa.";

    /// <summary>Puntos de la curva elegida. El editor los cambia y aquí se guardan en el servicio.</summary>
    public FanCurvePoint[]? CurvePoints
    {
        get => _curvePoints;
        set
        {
            if (!Set(ref _curvePoints, value) || _updatingCurve || _curveBuiltIn || value is null)
                return;
            _lastCurveEdit = DateTime.UtcNow;
            SaveSelectedCurve();
        }
    }

    public double? CurveTemperature { get => _curveTemperature; private set => Set(ref _curveTemperature, value); }

    public string CurveTemperatureText { get => _curveTemperatureText; private set => Set(ref _curveTemperatureText, value); }

    private void OnCurveChosen(ChoiceOption<string> chosen)
    {
        foreach (var option in CurveOptions)
            if (option != chosen)
                option.IsChecked = false;
        _selectedCurveId = chosen.Value;
        if (!_updatingCurve)
            ShowSelectedCurve(force: true);
    }

    private void OnSourceChosen(ChoiceOption<FanTempSource> chosen)
    {
        foreach (var option in SourceOptions)
            if (option != chosen)
                option.IsChecked = false;
        _curveSource = chosen.Value;
        OnPropertyChanged(nameof(CurveSourceText));
        UpdateCurveTemperature();
        if (_updatingCurve || _curveBuiltIn)
            return;
        _lastCurveEdit = DateTime.UtcNow;
        SaveSelectedCurve();
    }

    private void SaveSelectedCurve()
    {
        if (SelectedCurve is not { BuiltIn: false } curve || _curvePoints is null)
            return;
        var changed = curve with { Name = FanCurves.CleanName(_curveName), Source = _curveSource, Points = _curvePoints };
        _ = SaveCurveAsync(changed);
    }

    private async Task SaveCurveAsync(FanCurveDef curve)
    {
        var result = await FanClient.SaveCurveAsync(curve);
        Error = result.Error;
        if (result.Status is not null)
        {
            // Lo que acaba de escribir el usuario manda sobre la respuesta durante unos segundos.
            ApplyStatus(result.Status);
        }
    }

    private async Task CreateCurveAsync(FanCurveDef curve)
    {
        _idsBeforeCreate = Curves.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        Apply(await FanClient.SaveCurveAsync(curve));
    }

    private string NextName(string baseName)
    {
        var names = Curves.Select(c => c.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!names.Contains(baseName) && baseName != "Curva")
            return baseName;
        for (int i = 1; ; i++)
            if (!names.Contains($"{baseName} {i}"))
                return $"{baseName} {i}";
    }

    /// <summary>Muestra la curva elegida, salvo si el usuario la está editando.</summary>
    private void ShowSelectedCurve(bool force = false)
    {
        if (SelectedCurve is not { } curve)
            return;
        bool editingRecently = DateTime.UtcNow - _lastCurveEdit < EditHold || _nameDebounce.IsEnabled;
        if (force || !editingRecently)
        {
            _updatingCurve = true;
            try
            {
                _curveBuiltIn = curve.BuiltIn;
                OnPropertyChanged(nameof(CurveIsEditable));
                OnPropertyChanged(nameof(CurveHint));
                OnPropertyChanged(nameof(CurveDescription));
                CurveName = curve.Name;
                CurvePoints = curve.Points;
                _curveSource = curve.Source;
                foreach (var option in SourceOptions)
                    option.IsChecked = option.Value == curve.Source;
                OnPropertyChanged(nameof(CurveSourceText));
            }
            finally
            {
                _updatingCurve = false;
            }
        }
        UpdateCurveTemperature();
    }

    /// <summary>La raya de la gráfica: la temperatura a la que reacciona la curva ahora mismo.</summary>
    private void UpdateCurveTemperature()
    {
        float? cpu = _status?.CpuTemperature, gpu = _status?.GpuTemperature;
        CurveTemperature = FanCurves.Temperature(_curveSource, isGpuFan: false, cpu, gpu);
        CurveTemperatureText = _curveSource == FanTempSource.Auto && gpu is { } g
            ? $"La raya marca la temperatura de la placa ({CurveTemperature:0} °C); en la gráfica sería la GPU ({g:0} °C)."
            : "";
    }

    /// <summary>Rehace las listas de curvas solo si cambian (para no perder la selección cada segundo).</summary>
    private void RefreshLibrary()
    {
        var curves = Curves;
        string key = string.Join('|', curves.Select(c =>
            $"{c.Id}:{c.Name}:{c.Source}:{string.Join(',', c.Points.Select(p => $"{p.Temp:0.#}/{p.Duty:0.#}"))}"));
        if (key != _libraryKey)
        {
            _libraryKey = key;
            string? previous = _selectedCurveId;

            // Recién creada: se selecciona para editarla.
            if (_idsBeforeCreate is not null && curves.FirstOrDefault(c => !_idsBeforeCreate.Contains(c.Id)) is { } created)
            {
                _selectedCurveId = created.Id;
                _idsBeforeCreate = null;
            }
            if (SelectedCurve is null)
                _selectedCurveId = "balanced";

            _updatingCurve = true;
            BuiltInOptions = curves.Where(c => c.BuiltIn).Select(c => new ChoiceOption<string>(c.Name, c.Id, OnCurveChosen)).ToArray();
            UserOptions = curves.Where(c => !c.BuiltIn).Select(c => new ChoiceOption<string>(c.Name, c.Id, OnCurveChosen)).ToArray();
            foreach (var option in CurveOptions)
                option.IsChecked = option.Value == _selectedCurveId;
            _updatingCurve = false;
            // Solo se fuerza si cambia la curva elegida: si el usuario está escribiendo su nombre, no se le pisa.
            ShowSelectedCurve(force: previous != _selectedCurveId || _curvePoints is null);

            _updatingActive = true;
            ActiveBuiltIn = curves.Where(c => c.BuiltIn)
                .Select(c => new CurveChoice(c.Name, c.Id, FanCurves.ShortLabel(c.Id), c.Points, OnActiveChosen))
                .Prepend(new CurveChoice("BIOS", null, FanCurves.ShortLabel(null), null, OnActiveChosen))
                .ToArray();
            ActiveUser = curves.Where(c => !c.BuiltIn)
                .Select(c => new CurveChoice(c.Name, c.Id, FanCurves.ShortLabel(c.Id, c.Source), c.Points, OnActiveChosen))
                .ToArray();
            // Las fichas nuevas conservan la marca de la que estaba elegida.
            foreach (var option in ActiveOptions)
                option.IsChecked = option.Value == _activeId;
            _activeKey = "";
            _updatingActive = false;
            BuildActiveMenu();
        }
        else
        {
            ShowSelectedCurve();
        }

        // Modo general: lo que diga el servicio, salvo justo después de un clic.
        if (_status is not null && DateTime.UtcNow - _lastActiveEdit >= EditHold)
        {
            string activeKey = _status.ActiveCurveId ?? "";
            if (activeKey != _activeKey)
            {
                _activeKey = activeKey;
                _updatingActive = true;
                foreach (var option in ActiveOptions)
                    option.IsChecked = option.Value == _status.ActiveCurveId;
                _activeId = _status.ActiveCurveId;
                _updatingActive = false;
                NotifyActiveMenu();
            }
        }
        UpdateActiveDescription();
    }

    /// <summary>Opciones del desplegable de cada ventilador, por apartados.</summary>
    private IReadOnlyList<FollowOption> BuildFollowOptions()
    {
        string active = Curves.FirstOrDefault(c => c.Id == _status?.ActiveCurveId)?.Name ?? "BIOS";
        var options = new List<FollowOption> { new(FanMode.Auto, null, $"Modo general ({active})") };

        options.Add(FollowOption.Header("DE SERIE"));
        options.AddRange(Curves.Where(c => c.BuiltIn).Select(c => new FollowOption(FanMode.Curve, c.Id, c.Name, Indented: true)));

        var own = Curves.Where(c => !c.BuiltIn).ToArray();
        if (own.Length > 0)
        {
            options.Add(FollowOption.Header("TUS CURVAS"));
            options.AddRange(own.Select(c => new FollowOption(FanMode.Curve, c.Id, c.Name, Indented: true)));
        }

        options.Add(FollowOption.Header("OTROS"));
        options.Add(new FollowOption(FanMode.Manual, null, "Manual (porcentaje fijo)", Indented: true));
        options.Add(new FollowOption(FanMode.Bios, null, "BIOS", Indented: true));
        return options;
    }

    // ---------- Sondeo y órdenes ----------

    public async Task<int?> RefreshAsync()
    {
        CheckConflicts();
        var status = await FanClient.GetStatusAsync();
        if (status is null)
        {
            Notice = "El servicio de Aethervents no está en marcha: no se pueden controlar los ventiladores.";
            return RefreshMs;
        }
        ApplyStatus(status);
        return RefreshMs;
    }

    public async Task SetAsync(FanGroupViewModel group, FanMode mode, float? duty, string? curveId) =>
        Apply(await FanClient.SetAsync(group.ControlId, mode, duty, curveId));

    public async Task UnlockPumpAsync(FanGroupViewModel group)
    {
        var answer = System.Windows.MessageBox.Show(
            $"¿Seguro que «{group.Name}» no es la bomba de una refrigeración líquida?\n\n"
            + "Si es una bomba y la bajas de velocidad, el procesador se puede calentar en pocos minutos. "
            + "Si más adelante gira como una bomba (más de 2500 RPM), Aethervents la volverá a proteger sola.\n\n"
            + "El ventilador quedará en manos de la BIOS hasta que elijas qué sigue.",
            "No es una bomba", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning,
            System.Windows.MessageBoxResult.No);
        if (answer != System.Windows.MessageBoxResult.Yes)
            return;
        Apply(await FanClient.UnlockPumpAsync(group.ControlId));
    }

    public async Task IdentifyAsync(FanGroupViewModel group) =>
        Apply(await FanClient.IdentifyAsync(group.ControlId));

    public async Task JoinAsync(string memberId, string? leaderId) =>
        Apply(await FanClient.JoinAsync(memberId, leaderId));

    /// <summary>Recoloca las tarjetas tras ocultar o mostrar una.</summary>
    public void Relayout()
    {
        _layoutKey = "";
        if (_status is not null)
            ApplyStatus(_status);
    }

    private void Apply(FanResult result)
    {
        Error = result.Error;
        if (result.Status is not null)
            ApplyStatus(result.Status);
    }

    private void ApplyStatus(FanStatus status)
    {
        _status = status;
        Notice = status.Available ? null : status.Note;
        Thermal = status.SensorsLost
            ? "Sin lectura de temperatura de la CPU: los ventiladores controlados han vuelto a la BIOS."
            : status.ThermalOverride
                ? "Temperatura alta: los ventiladores controlados están al 100 % hasta que baje."
                : null;
        RefreshLibrary();

        // Una tarjeta por canal que no esté unido a otro.
        var follow = BuildFollowOptions();
        var membersByLeader = status.Channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
        var leaders = status.Channels.Where(c => c.GroupLeader is null).ToArray();
        int followers = FanSlots.Followers(status.Channels);
        _followersShort = followers switch
        {
            0 => "ningún ventilador lo sigue",
            1 => "lo sigue 1 ventilador",
            _ => $"lo siguen {followers} ventiladores",
        };
        OnPropertyChanged(nameof(ActiveSummary));
        FollowersText = followers switch
        {
            0 => "Ningún ventilador sigue el modo general: elígelo en el desplegable de cada uno.",
            1 => "Lo sigue 1 ventilador. También se cambia desde el icono de la bandeja y desde Inicio.",
            _ => $"Lo siguen {followers} ventiladores. También se cambia desde el icono de la bandeja y desde Inicio.",
        };

        foreach (var leader in leaders)
        {
            if (!_groups.TryGetValue(leader.ControlId, out var group))
                _groups[leader.ControlId] = group = new FanGroupViewModel(this, leader);
            group.Update(leader, membersByLeader[leader.ControlId].ToArray(), status.Channels, follow);
        }

        string key = string.Join('|', leaders.Select(l =>
            $"{l.ControlId}:{_groups[l.ControlId].IsHidden}:{string.Join(',', membersByLeader[l.ControlId].Select(m => m.ControlId))}"));
        if (key == _layoutKey)
            return;
        _layoutKey = key;

        BoardGroups.Clear();
        GpuGroups.Clear();
        HiddenGroups.Clear();
        VisibleGroups.Clear();
        foreach (var leader in leaders)
        {
            var group = _groups[leader.ControlId];
            (group.IsHidden ? HiddenGroups : leader.IsGpu ? GpuGroups : BoardGroups).Add(group);
        }
        // Mosaico: primero la placa, luego la gráfica.
        foreach (var group in BoardGroups.Concat(GpuGroups))
            VisibleGroups.Add(group);
        // Si el ventilador abierto ya no tiene tarjeta (se unió a otro), se cierra el panel.
        if (EditingGroup is { } editing && !leaders.Any(l => l.ControlId == editing.ControlId))
            EditingGroup = null;
        OnPropertyChanged(nameof(HasGpuGroups));
        OnPropertyChanged(nameof(HasHidden));
        OnPropertyChanged(nameof(HasUntested));
        OnPropertyChanged(nameof(HiddenTitle));
    }

    /// <summary>Otro programa de ventiladores abierto a la vez se pelearía por el mismo chip.</summary>
    private void CheckConflicts()
    {
        if (DateTime.UtcNow - _lastConflictCheck < ConflictCheckEvery)
            return;
        _lastConflictCheck = DateTime.UtcNow;

        string[] names = ["FanControl", "MSIAfterburner"];
        var running = names.Where(n =>
        {
            var processes = Process.GetProcessesByName(n);
            foreach (var p in processes)
                p.Dispose();
            return processes.Length > 0;
        }).ToArray();

        Conflict = running.Length > 0
            ? $"{string.Join(" y ", running.Select(n => n == "MSIAfterburner" ? "MSI Afterburner" : "Fan Control"))} está abierto: " +
              "ciérralo antes de usar este control, o los dos programas se pelearán por los mismos ventiladores."
            : null;
    }
}
