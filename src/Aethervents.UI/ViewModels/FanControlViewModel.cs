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
    private bool _isManual;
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

    /// <summary>Marcado por el usuario como «sin conectar»: se muestra atenuado.</summary>
    public bool IsUnused { get => _isUnused; private set => Set(ref _isUnused, value); }

    public bool IsManual
    {
        get => _isManual;
        set
        {
            if (!Set(ref _isManual, value))
                return;
            OnPropertyChanged(nameof(IsBios));
            if (!_updating)
            {
                _lastUserEdit = DateTime.UtcNow;
                _ = _owner.SetAsync(this, value ? FanMode.Manual : FanMode.Bios, value ? (float)ManualDuty : null);
            }
        }
    }

    public bool IsBios
    {
        get => !_isManual;
        set
        {
            if (value)
                IsManual = false;
        }
    }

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
                OnPropertyChanged(nameof(CanControl));
            }
        }
    }

    public bool IsLocked => LockReason is not null;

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
        LockReason = info.LockReason;
        Warning = info.Warning;
        IdentifyLeft = info.IdentifySecondsLeft;

        // No pisar lo que el usuario acaba de tocar mientras su orden llega al servicio.
        if (DateTime.UtcNow - _lastUserEdit < UserEditHold || _debounce.IsEnabled)
            return;

        _updating = true;
        try
        {
            IsManual = info.Mode == FanMode.Manual;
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

    public FanControlViewModel()
    {
        ReleaseAllCommand = new RelayCommand(async _ => Apply(await FanClient.ReleaseAllAsync()));
    }

    public ObservableCollection<FanChannelViewModel> Channels { get; } = [];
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
        Thermal = status.SensorsLost
            ? "Sin lectura de temperatura de la CPU: los ventiladores en manual han vuelto a la BIOS."
            : status.ThermalOverride
                ? "Temperatura alta: los ventiladores en manual están al 100 % hasta que baje."
                : null;

        string key = string.Join('|', status.Channels.Select(c => c.ControlId));
        if (key != _layoutKey)
        {
            Channels.Clear();
            foreach (var info in status.Channels)
                Channels.Add(new FanChannelViewModel(this, info));
            _layoutKey = key;
            return;
        }

        foreach (var info in status.Channels)
            Channels.FirstOrDefault(c => c.ControlId == info.ControlId)?.Update(info);
    }

    /// <summary>Otro programa de ventiladores abierto a la vez se pelearía por el mismo chip.</summary>
    private void CheckConflicts()
    {
        if (DateTime.UtcNow - _lastConflictCheck < ConflictCheckEvery)
            return;
        _lastConflictCheck = DateTime.UtcNow;

        string[] names = ["FanControl"];
        var running = names.Where(n =>
        {
            var processes = Process.GetProcessesByName(n);
            foreach (var p in processes)
                p.Dispose();
            return processes.Length > 0;
        }).ToArray();

        Conflict = running.Length > 0
            ? "Fan Control está abierto: ciérralo antes de usar este control, o los dos programas se pelearán por los mismos ventiladores."
            : null;
    }
}
