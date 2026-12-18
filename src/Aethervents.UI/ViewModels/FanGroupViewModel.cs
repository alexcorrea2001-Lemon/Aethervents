using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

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
