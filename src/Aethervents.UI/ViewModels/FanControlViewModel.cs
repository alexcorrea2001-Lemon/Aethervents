using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>
/// Un canal de ventilador. La interfaz solo pide cosas: el servicio decide y aplica las protecciones.
/// Mientras el usuario mueve el deslizador, el sondeo no le pisa el valor.
/// </summary>
public sealed class FanChannelViewModel : ObservableObject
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
    private FanMode _mode = FanMode.Auto;
    private double _manualDuty = 60;
    private string? _lockReason;
    private string? _warning;
    private int? _identifyLeft;
    private bool _isUnused;
    private bool _hasRpm;

    public FanChannelViewModel(FanControlViewModel owner, FanChannelInfo info)
    {
        _owner = owner;
        ControlId = info.ControlId;
        FanId = info.FanId;
        OriginalName = info.Name;
        IdentifyCommand = new RelayCommand(_ => _ = _owner.IdentifyAsync(this), _ => !IsLocked && IdentifyLeft is null);
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await _owner.SetAsync(this, FanMode.Manual, (float)ManualDuty);
        };
        Update(info);
    }

    public string ControlId { get; }
    public string? FanId { get; }
    public string OriginalName { get; }
    public RelayCommand IdentifyCommand { get; }

    public string Name { get => _name; private set => Set(ref _name, value); }
    public string RpmText { get => _rpmText; private set => Set(ref _rpmText, value); }
    public string DutyText { get => _dutyText; private set => Set(ref _dutyText, value); }

    /// <summary>Quién manda ahora mismo en el canal.</summary>
    public string StateText { get => _stateText; private set => Set(ref _stateText, value); }

    /// <summary>Marcado por el usuario como «sin conectar»: se muestra atenuado.</summary>
    public bool IsUnused { get => _isUnused; private set => Set(ref _isUnused, value); }

    /// <summary>Modo del canal. Al cambiarlo el usuario, se envía al servicio.</summary>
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
            }
        }
    }

    public bool IsLocked => LockReason is not null;

    /// <summary>Los controles se ocultan en los canales bloqueados (bombas): solo se ve el aviso.</summary>
    public bool ShowControls => !IsLocked;

    /// <summary>Manual solo con lectura de RPM: sin ella no se puede vigilar el ventilador.</summary>
    public bool CanControl => !IsLocked && _hasRpm;

    private bool HasRpm
    {
        set
        {
            if (_hasRpm == value)
                return;
            _hasRpm = value;
            OnPropertyChanged(nameof(CanControl));
        }
    }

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

    public void Update(FanChannelInfo info)
    {
        var prefs = SensorPreferencesService.Instance.Current;
        Name = FanId is null ? OriginalName : prefs.DisplayName(FanId, OriginalName, SensorKind.Fan);
        IsUnused = FanId is not null && prefs.RoleOf(FanId) == FanRole.Unused;

        HasRpm = info.Rpm is not null;
        RpmText = info.Rpm is { } rpm ? (rpm == 0 ? "Parado" : SensorFormat.Value(SensorKind.Fan, rpm)) : "Sin sensor";
        DutyText = info.Duty is { } duty ? $"{duty:0} %" : "—";
        StateText = info.LockReason is not null ? "Solo vigilancia"
            : info.Target is { } target ? $"Aethervents lo pone al {target:0} %"
            : "Lo controla la BIOS";
        LockReason = info.LockReason;
        Warning = info.Warning;
        IdentifyLeft = info.IdentifySecondsLeft;

        // No pisar lo que el usuario acaba de tocar mientras su orden llega al servicio.
        if (DateTime.UtcNow - _lastUserEdit < UserEditHold || _debounce.IsEnabled)
            return;

        _updating = true;
        try
        {
            Mode = info.Mode;
            ManualDuty = info.ManualDuty;
        }
        finally
        {
            _updating = false;
        }
    }
}

/// <summary>Pantalla Fan Control: un canal por ventilador de la placa, con BIOS o porcentaje manual.</summary>
public sealed class FanControlViewModel : ObservableObject
{
    private const int RefreshMs = 1000;
    private static readonly TimeSpan ConflictCheckEvery = TimeSpan.FromSeconds(5);

    private string _layoutKey = "";
    private string? _notice;
    private string? _error;
    private string? _thermal;
    private string? _conflict;
    private DateTime _lastConflictCheck = DateTime.MinValue;

    private FanPreset _preset = FanPreset.Bios;
    private bool _updatingPreset;
    private string _presetDescription = FanCurves.Description(FanPreset.Bios);
    private string _sourceText = "";

    public FanControlViewModel()
    {
        ReleaseAllCommand = new RelayCommand(async _ => Apply(await FanClient.ReleaseAllAsync()));
        Presets = Enum.GetValues<FanPreset>()
            .Select(p => new ChoiceOption<FanPreset>(FanCurves.Name(p), p, OnPresetChosen))
            .ToArray();
        _updatingPreset = true;
        Presets[0].IsChecked = true;
        _updatingPreset = false;
    }

    /// <summary>BIOS · Silencioso · Equilibrado · Rendimiento · Máximo.</summary>
    public IReadOnlyList<ChoiceOption<FanPreset>> Presets { get; }

    public string PresetDescription { get => _presetDescription; private set => Set(ref _presetDescription, value); }

    /// <summary>Temperatura que siguen los canales en Auto.</summary>
    public string SourceText { get => _sourceText; private set => Set(ref _sourceText, value); }

    private void OnPresetChosen(ChoiceOption<FanPreset> chosen)
    {
        foreach (var option in Presets)
            if (option != chosen)
                option.IsChecked = false;
        _preset = chosen.Value;
        PresetDescription = FanCurves.Description(chosen.Value);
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

    /// <summary>Ventiladores de la placa.</summary>
    public ObservableCollection<FanChannelViewModel> Channels { get; } = [];

    /// <summary>Ventiladores de la tarjeta gráfica.</summary>
    public ObservableCollection<FanChannelViewModel> GpuChannels { get; } = [];

    public bool HasGpuChannels => GpuChannels.Count > 0;
    public RelayCommand ReleaseAllCommand { get; }

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) OnPropertyChanged(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public string? Error { get => _error; private set { if (Set(ref _error, value)) OnPropertyChanged(nameof(HasError)); } }
    public bool HasError => Error is not null;

    public string? Thermal { get => _thermal; private set { if (Set(ref _thermal, value)) OnPropertyChanged(nameof(HasThermal)); } }
    public bool HasThermal => Thermal is not null;

    public string? Conflict { get => _conflict; private set { if (Set(ref _conflict, value)) OnPropertyChanged(nameof(HasConflict)); } }
    public bool HasConflict => Conflict is not null;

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

    public async Task SetAsync(FanChannelViewModel channel, FanMode mode, float? duty)
    {
        Apply(await FanClient.SetAsync(channel.ControlId, mode, duty));
    }

    public async Task IdentifyAsync(FanChannelViewModel channel)
    {
        Apply(await FanClient.IdentifyAsync(channel.ControlId));
    }

    private void Apply(FanResult result)
    {
        Error = result.Error;
        if (result.Status is not null)
            ApplyStatus(result.Status);
    }

    private void ApplyStatus(FanStatus status)
    {
        Notice = status.Available ? null : status.Note;
        ShowPreset(status.Preset);
        SourceText = status.SourceTemperature is { } t
            ? $"Los ventiladores en Auto siguen la temperatura más alta entre CPU y GPU: ahora {t:0} °C."
            : "Los ventiladores en Auto siguen la temperatura más alta entre CPU y GPU.";
        Thermal = status.SensorsLost
            ? "Sin lectura de temperatura de la CPU: los ventiladores en manual han vuelto a la BIOS."
            : status.ThermalOverride
                ? "Temperatura alta: los ventiladores en manual están al 100 % hasta que baje."
                : null;

        string key = string.Join('|', status.Channels.Select(c => c.ControlId));
        if (key != _layoutKey)
        {
            Channels.Clear();
            GpuChannels.Clear();
            foreach (var info in status.Channels)
                (info.IsGpu ? GpuChannels : Channels).Add(new FanChannelViewModel(this, info));
            _layoutKey = key;
            OnPropertyChanged(nameof(HasGpuChannels));
            return;
        }

        foreach (var info in status.Channels)
            Channels.Concat(GpuChannels).FirstOrDefault(c => c.ControlId == info.ControlId)?.Update(info);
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
