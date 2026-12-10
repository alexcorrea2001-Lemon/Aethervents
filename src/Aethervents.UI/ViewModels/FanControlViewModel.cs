using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Opción de «Unir con…»: el canal que mandará en el grupo.</summary>
public sealed record JoinOption(string LeaderId, string Label);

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
    private string _dutyText = "—";
    private string _stateText = "";
    private string? _membersText;
    private FanMode _mode = FanMode.Auto;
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
            await _owner.SetAsync(this, FanMode.Manual, (float)ManualDuty);
        };
    }

    private static SensorPreferences Prefs => SensorPreferencesService.Instance.Current;

    public string ControlId { get; }
    public string? FanId { get; }
    public string OriginalName { get; }
    public string? ChipId { get; }
    public bool IsGpu { get; }

    /// <summary>Clave del nombre propio: la del sensor de RPM, para que el nombre sea el mismo en todas las pantallas.</summary>
    public string NameKey { get; }

    /// <summary>Clave de visibilidad en Ventiladores (distinta de la de Monitorización).</summary>
    public string VisibilityKey => FanVisibility.Key(ControlId);

    public RelayCommand IdentifyCommand { get; }
    public RelayCommand ToggleEditCommand { get; }

    /// <summary>Une este ventilador al que se pasa como parámetro (el que mandará).</summary>
    public RelayCommand JoinCommand { get; }

    /// <summary>Se oculta solo: canal de la placa que nunca ha girado (nada conectado).</summary>
    public bool AutoHidden { get; private set; }

    public bool IsHidden => !Prefs.IsVisible(VisibilityKey, AutoHidden);

    public string Name { get => _name; private set => Set(ref _name, value); }
    public string RpmText { get => _rpmText; private set => Set(ref _rpmText, value); }
    public string DutyText { get => _dutyText; private set => Set(ref _dutyText, value); }
    public string StateText { get => _stateText; private set => Set(ref _stateText, value); }

    /// <summary>«Unido: Fan #3», o null si va solo.</summary>
    public string? MembersText
    {
        get => _membersText;
        private set
        {
            if (Set(ref _membersText, value))
                OnPropertyChanged(nameof(HasMembers));
        }
    }

    public bool HasMembers => MembersText is not null;

    public FanMode Mode
    {
        get => _mode;
        private set
        {
            if (!Set(ref _mode, value))
                return;
            OnPropertyChanged(nameof(IsAuto));
            OnPropertyChanged(nameof(IsManual));
            OnPropertyChanged(nameof(IsBios));
            if (!_updating)
            {
                _lastUserEdit = DateTime.UtcNow;
                _ = _owner.SetAsync(this, value, value == FanMode.Manual ? (float)ManualDuty : null);
            }
        }
    }

    public bool IsAuto { get => Mode == FanMode.Auto; set { if (value) Mode = FanMode.Auto; } }
    public bool IsManual { get => Mode == FanMode.Manual; set { if (value) Mode = FanMode.Manual; } }
    public bool IsBios { get => Mode == FanMode.Bios; set { if (value) Mode = FanMode.Bios; } }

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
                OnPropertyChanged(nameof(ShowControls));
                OnPropertyChanged(nameof(CanControl));
                OnPropertyChanged(nameof(CanJoin));
            }
        }
    }

    public bool IsLocked => LockReason is not null;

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
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string IdentifyText => IdentifyLeft is { } s ? $"Girando… {s} s" : "Identificar";

    // ---------- Editor de la tarjeta ----------

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (Set(ref _isEditing, value) && !value)
                SensorPreferencesService.Instance.Save();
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

    public void Update(FanChannelInfo leader, IReadOnlyList<FanChannelInfo> members, IReadOnlyList<FanChannelInfo> all)
    {
        AutoHidden = FanVisibility.AutoHidden(leader, members);
        Name = DisplayName();

        // RPM de todos los ventiladores del grupo.
        var rpms = members.Prepend(leader).Select(c => c.Rpm).ToArray();
        _hasRpm = leader.Rpm is not null;
        OnPropertyChanged(nameof(CanControl));
        var culture = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        RpmText = rpms.All(r => r is null) ? "Sin sensor"
            : rpms.All(r => r is 0f) ? "Parado"
            : string.Join(" · ", rpms.Select(r => r is { } v ? v.ToString("#,0", culture) : "—")) + " RPM";

        DutyText = leader.Duty is { } duty ? $"{duty:0} %" : "—";
        StateText = leader.LockReason is not null ? "Solo vigilancia"
            : leader.Target is { } target ? $"Aethervents lo pone al {target:0} %"
            : "Lo controla la BIOS";
        LockReason = leader.LockReason;
        Warning = leader.Warning ?? members.Select(m => m.Warning).FirstOrDefault(w => w is not null);
        IdentifyLeft = leader.IdentifySecondsLeft;

        MembersText = members.Count == 0 ? null
            : "Unido: " + string.Join(", ", members.Select(NameOf));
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
            // No pisar lo que el usuario acaba de tocar mientras su orden llega al servicio.
            if (DateTime.UtcNow - _lastUserEdit >= UserEditHold && !_debounce.IsEnabled)
            {
                Mode = leader.Mode;
                ManualDuty = leader.ManualDuty;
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
/// Pantalla Ventiladores: modo general con su curva, un grupo por tarjeta (placa y gráfica)
/// y los ventiladores ocultos aparte.
/// </summary>
public sealed class FanControlViewModel : ObservableObject
{
    private const int RefreshMs = 1000;
    private static readonly TimeSpan ConflictCheckEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CurveEditHold = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, FanGroupViewModel> _groups = new(StringComparer.Ordinal);
    private FanStatus? _status;
    private string _layoutKey = "";
    private string? _notice;
    private string? _error;
    private string? _thermal;
    private string? _conflict;
    private DateTime _lastConflictCheck = DateTime.MinValue;
    private bool _showHidden;

    private FanPreset _preset = FanPreset.Bios;
    private bool _updatingPreset;
    private string _presetDescription = FanCurves.Description(FanPreset.Bios);
    private string _sourceText = "";

    private FanCurveTarget _curveTarget = FanCurveTarget.Board;
    private FanCurvePoint[]? _curvePoints;
    private bool _updatingCurve;
    private DateTime _lastCurveEdit = DateTime.MinValue;
    private double? _curveTemperature;
    private FanTempSource _boardSource = FanTempSource.Max;

    public FanControlViewModel()
    {
        ReleaseAllCommand = new RelayCommand(async _ => Apply(await FanClient.ReleaseAllAsync()));
        ResetCurveCommand = new RelayCommand(_ => CurvePoints = FanCurves.DefaultCustom());

        Presets = Enum.GetValues<FanPreset>()
            .Select(p => new ChoiceOption<FanPreset>(FanCurves.Name(p), p, OnPresetChosen))
            .ToArray();
        CurveTargets =
        [
            new("Placa base", FanCurveTarget.Board, OnCurveTargetChosen),
            new("Gráfica", FanCurveTarget.Gpu, OnCurveTargetChosen),
        ];
        BoardSources = Enum.GetValues<FanTempSource>()
            .Select(s => new ChoiceOption<FanTempSource>(FanCurves.SourceName(s), s, OnSourceChosen))
            .ToArray();

        _updatingPreset = _updatingCurve = true;
        Presets[0].IsChecked = true;
        CurveTargets[0].IsChecked = true;
        BoardSources[0].IsChecked = true;
        _updatingPreset = _updatingCurve = false;
    }

    public ObservableCollection<FanGroupViewModel> BoardGroups { get; } = [];
    public ObservableCollection<FanGroupViewModel> GpuGroups { get; } = [];
    public ObservableCollection<FanGroupViewModel> HiddenGroups { get; } = [];

    public bool HasGpuGroups => GpuGroups.Count > 0;
    public bool HasHidden => HiddenGroups.Count > 0;
    public string HiddenTitle => $"Ocultos ({HiddenGroups.Count})";

    public bool ShowHidden { get => _showHidden; set => Set(ref _showHidden, value); }

    public RelayCommand ReleaseAllCommand { get; }
    public RelayCommand ResetCurveCommand { get; }

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) OnPropertyChanged(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public string? Error { get => _error; private set { if (Set(ref _error, value)) OnPropertyChanged(nameof(HasError)); } }
    public bool HasError => Error is not null;

    public string? Thermal { get => _thermal; private set { if (Set(ref _thermal, value)) OnPropertyChanged(nameof(HasThermal)); } }
    public bool HasThermal => Thermal is not null;

    public string? Conflict { get => _conflict; private set { if (Set(ref _conflict, value)) OnPropertyChanged(nameof(HasConflict)); } }
    public bool HasConflict => Conflict is not null;

    // ---------- Modo general ----------

    /// <summary>BIOS · Silencioso · Equilibrado · Rendimiento · Máximo · Personalizado.</summary>
    public IReadOnlyList<ChoiceOption<FanPreset>> Presets { get; }

    public string PresetDescription { get => _presetDescription; private set => Set(ref _presetDescription, value); }

    public string SourceText { get => _sourceText; private set => Set(ref _sourceText, value); }

    private void OnPresetChosen(ChoiceOption<FanPreset> chosen)
    {
        foreach (var option in Presets)
            if (option != chosen)
                option.IsChecked = false;
        _preset = chosen.Value;
        PresetDescription = FanCurves.Description(chosen.Value);
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(ShowCurve));
        OnPropertyChanged(nameof(ShowSources));
        RefreshCurve(force: true);
        if (!_updatingPreset)
            _ = SetPresetAsync(chosen.Value);
    }

    private async Task SetPresetAsync(FanPreset preset) => Apply(await FanClient.SetPresetAsync(preset));

    private void ShowPreset(FanPreset preset)
    {
        if (preset == _preset)
            return;
        _updatingPreset = true;
        try
        {
            Presets.First(p => p.Value == preset).IsChecked = true;
        }
        finally
        {
            _updatingPreset = false;
        }
    }

    // ---------- Curva ----------

    public IReadOnlyList<ChoiceOption<FanCurveTarget>> CurveTargets { get; }
    public IReadOnlyList<ChoiceOption<FanTempSource>> BoardSources { get; }

    public bool IsCustom => _preset == FanPreset.Custom;
    public bool ShowCurve => _preset != FanPreset.Bios;
    public bool ShowSources => IsCustom && _curveTarget == FanCurveTarget.Board;

    public string CurveHint => IsCustom
        ? "Arrastra los puntos. Doble clic en un hueco añade un punto; clic derecho en un punto lo quita. Nunca baja del 30 %."
        : "Curva de este modo. Para dibujar la tuya, elige Personalizado.";

    /// <summary>Puntos de la curva que se ve. El editor los cambia y aquí se envían al servicio.</summary>
    public FanCurvePoint[]? CurvePoints
    {
        get => _curvePoints;
        set
        {
            if (!Set(ref _curvePoints, value) || _updatingCurve || !IsCustom || value is null)
                return;
            _lastCurveEdit = DateTime.UtcNow;
            _ = SendCurveAsync(value);
        }
    }

    public double? CurveTemperature { get => _curveTemperature; private set => Set(ref _curveTemperature, value); }

    private async Task SendCurveAsync(FanCurvePoint[] points) =>
        Apply(await FanClient.SetCurveAsync(_curveTarget, points, _boardSource));

    private void OnCurveTargetChosen(ChoiceOption<FanCurveTarget> chosen)
    {
        foreach (var option in CurveTargets)
            if (option != chosen)
                option.IsChecked = false;
        _curveTarget = chosen.Value;
        OnPropertyChanged(nameof(ShowSources));
        RefreshCurve(force: true);
    }

    private void OnSourceChosen(ChoiceOption<FanTempSource> chosen)
    {
        foreach (var option in BoardSources)
            if (option != chosen)
                option.IsChecked = false;
        _boardSource = chosen.Value;
        if (!_updatingCurve && IsCustom && _curvePoints is not null)
        {
            _lastCurveEdit = DateTime.UtcNow;
            _ = SendCurveAsync(_curvePoints);
        }
    }

    /// <summary>Muestra la curva del modo y de la parte elegidas, salvo si el usuario acaba de tocarla.</summary>
    private void RefreshCurve(bool force = false)
    {
        OnPropertyChanged(nameof(CurveHint));
        CurveTemperature = _curveTarget == FanCurveTarget.Gpu ? _status?.GpuTemperature : _status?.SourceTemperature;
        if (!force && DateTime.UtcNow - _lastCurveEdit < CurveEditHold)
            return;

        _updatingCurve = true;
        try
        {
            CurvePoints = IsCustom
                ? (_curveTarget == FanCurveTarget.Gpu ? _status?.GpuCurve : _status?.BoardCurve) ?? FanCurves.DefaultCustom()
                : FanCurves.PresetPoints(_preset);

            if (_status is not null)
            {
                var source = BoardSources.First(o => o.Value == _status.BoardSource);
                if (!source.IsChecked)
                    source.IsChecked = true;
            }
        }
        finally
        {
            _updatingCurve = false;
        }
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

    public async Task SetAsync(FanGroupViewModel group, FanMode mode, float? duty) =>
        Apply(await FanClient.SetAsync(group.ControlId, mode, duty));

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
        ShowPreset(status.Preset);

        string gpuPart = status.GpuTemperature is { } g ? $"; la gráfica, la suya ({g:0} °C)" : "; la gráfica, la suya";
        string boardSource = status.Preset == FanPreset.Custom && status.BoardSource != FanTempSource.Max
            ? $"la temperatura de la {FanCurves.SourceName(status.BoardSource)}"
            : "la temperatura más alta entre CPU y GPU";
        SourceText = $"La placa sigue {boardSource}"
                     + (status.SourceTemperature is { } s ? $" (ahora {s:0} °C)" : "") + gpuPart + ".";

        Thermal = status.SensorsLost
            ? "Sin lectura de temperatura de la CPU: los ventiladores controlados han vuelto a la BIOS."
            : status.ThermalOverride
                ? "Temperatura alta: los ventiladores controlados están al 100 % hasta que baje."
                : null;
        RefreshCurve();

        // Una tarjeta por canal que no esté unido a otro.
        var membersByLeader = status.Channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
        var leaders = status.Channels.Where(c => c.GroupLeader is null).ToArray();

        foreach (var leader in leaders)
        {
            if (!_groups.TryGetValue(leader.ControlId, out var group))
                _groups[leader.ControlId] = group = new FanGroupViewModel(this, leader);
            group.Update(leader, membersByLeader[leader.ControlId].ToArray(), status.Channels);
        }

        string key = string.Join('|', leaders.Select(l =>
            $"{l.ControlId}:{_groups[l.ControlId].IsHidden}:{string.Join(',', membersByLeader[l.ControlId].Select(m => m.ControlId))}"));
        if (key == _layoutKey)
            return;
        _layoutKey = key;

        BoardGroups.Clear();
        GpuGroups.Clear();
        HiddenGroups.Clear();
        foreach (var leader in leaders)
        {
            var group = _groups[leader.ControlId];
            (group.IsHidden ? HiddenGroups : leader.IsGpu ? GpuGroups : BoardGroups).Add(group);
        }
        OnPropertyChanged(nameof(HasGpuGroups));
        OnPropertyChanged(nameof(HasHidden));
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
