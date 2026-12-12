using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using Aethervents.Core.Lighting;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Un dispositivo de OpenRGB con su interruptor, su color actual y si sigue el general.</summary>
public sealed class LightingDeviceRow : ObservableObject
{
    private readonly LightingViewModel _owner;
    private bool _isEnabled;
    private bool _isCustom;
    private LightingMode _mode;
    private Brush _colorBrush = Brushes.Transparent;

    public LightingDeviceRow(LightingViewModel owner, LightingDeviceInfo info)
    {
        _owner = owner;
        Key = info.Key;
        Name = info.Name;
        TypeName = info.TypeName;
        Detail = $"{info.TypeName} · {info.Leds} LED" + (info.Zones > 1 ? $" en {info.Zones} zonas" : "");
        Supported = info.Supported;
        HardwareModes = info.HardwareModes ?? [];
        IsRam = info.TypeName == OpenRgbProtocol.TypeName(1);
        _isEnabled = info.Enabled;
        EditCommand = new RelayCommand(_ => _owner.OpenDevice(this));
        Update(info, includeEnabled: false);
    }

    public string Key { get; }
    public string Name { get; }
    public string TypeName { get; }
    public string Detail { get; }
    public bool Supported { get; }

    /// <summary>Efectos propios del dispositivo (sus modos de OpenRGB, menos «Direct»).</summary>
    public IReadOnlyList<string> HardwareModes { get; }
    public bool IsRam { get; }
    public RelayCommand EditCommand { get; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (Set(ref _isEnabled, value))
                _owner.DeviceToggled(this);
        }
    }

    public bool IsCustom { get => _isCustom; private set => Set(ref _isCustom, value); }

    /// <summary>Color que lleva ahora (transparente si no se le envía nada).</summary>
    public Brush ColorBrush { get => _colorBrush; private set => Set(ref _colorBrush, value); }

    /// <summary>«Arcoíris · General» o «Estático · Propio».</summary>
    public string ModeText => !_isEnabled ? "Sin controlar"
        : $"{LightingEffects.ModeName(_mode)} · {(_isCustom ? "Propio" : "General")}";

    /// <summary>Actualiza con lo que dice el servicio.</summary>
    public void Update(LightingDeviceInfo info, bool includeEnabled)
    {
        if (includeEnabled && _isEnabled != info.Enabled)
        {
            _isEnabled = info.Enabled;
            OnPropertyChanged(nameof(IsEnabled));
        }
        IsCustom = info.Custom;
        _mode = info.Mode;
        ColorBrush = info.Enabled && info.CurrentColor is { } hex ? LightingEffectEditor.ToBrush(hex) : Brushes.Transparent;
        OnPropertyChanged(nameof(ModeText));
    }

    /// <summary>Cambio local (antes de que conteste el servicio).</summary>
    public void SetCustom(bool custom, LightingMode mode)
    {
        IsCustom = custom;
        _mode = mode;
        OnPropertyChanged(nameof(ModeText));
    }
}

/// <summary>
/// Iluminación: activar, ajuste general, dispositivos (cada uno con el general o su propio ajuste) y OpenRGB.
/// Los cambios se envían al servicio al poco de hacerlos (los deslizadores no mandan cada píxel).
/// </summary>
public sealed class LightingViewModel : ObservableObject
{
    private static readonly TimeSpan EditHold = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private LightingSettings _settings = new();
    private DateTime _lastEdit = DateTime.MinValue;
    private bool _serviceUp;
    private bool _connected;
    private string? _note;
    private string? _error;
    private string _serverText = "";
    private Brush _previewBrush = Brushes.Transparent;
    private string _previewText = "";
    private string _devicesKey = "";
    private string? _pendingOpenKey;
    private LightingDeviceRow? _editingDevice;
    private float? _cpu;
    private float? _gpu;
    private string? _conflict;
    private DateTime _lastConflictCheck = DateTime.MinValue;
    private string _profilesKey = "";

    /// <param name="openDeviceKey">Si se da, abre el panel de ese dispositivo en cuanto aparezca.</param>
    public LightingViewModel(string? openDeviceKey = null)
    {
        _pendingOpenKey = openDeviceKey;
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await SaveAsync();
        };

        General = new LightingEffectEditor(immediate =>
        {
            _settings.SetGeneral(General!.Effect);
            Edited(immediate);
        });
        DeviceEditor = new LightingEffectEditor(immediate =>
        {
            if (_editingDevice is not { } row || !_settings.IsCustom(row.Key))
                return;
            var effect = DeviceEditor!.Effect;
            _settings.Custom[row.Key] = effect;
            row.SetCustom(true, effect.Mode);
            UpdateEditorTemperatures();
            Edited(immediate);
        }, forDevice: true);

        RescanCommand = new RelayCommand(async _ => Apply((await LightingClient.RescanAsync()).Status));
        CloseDrawerCommand = new RelayCommand(_ => EditingDevice = null);
        ResetDeviceCommand = new RelayCommand(_ => EditingIsCustom = false);

        ApplySettings(_settings);
    }

    // ---------- Estado ----------

    public bool ServiceUp { get => _serviceUp; private set => Set(ref _serviceUp, value); }

    public bool Connected
    {
        get => _connected;
        private set
        {
            if (Set(ref _connected, value))
            {
                OnPropertyChanged(nameof(NotConnected));
                OnPropertyChanged(nameof(NoProfiles));
            }
        }
    }

    public bool NotConnected => !_connected && Enabled;

    public string? Note
    {
        get => _note;
        private set
        {
            if (Set(ref _note, value))
                OnPropertyChanged(nameof(HasNote));
        }
    }

    public bool HasNote => !string.IsNullOrEmpty(Note);

    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(Error);
    public string ServerText { get => _serverText; private set => Set(ref _serverText, value); }

    // ---------- Ajustes ----------

    public bool Enabled
    {
        get => _settings.Enabled;
        set
        {
            if (_settings.Enabled == value)
                return;
            _settings.Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NotConnected));
            OnPropertyChanged(nameof(HasConflict));
            Edited(immediate: true);
        }
    }

    /// <summary>Otro programa de luces abierto a la vez (Armoury Crate, RGB Fusion, Gigabyte Control Center), si lo hay.</summary>
    public string? Conflict
    {
        get => _conflict;
        private set
        {
            if (Set(ref _conflict, value))
                OnPropertyChanged(nameof(HasConflict));
        }
    }

    /// <summary>Solo avisa si Aethervents controla las luces: desactivado no se pelea con nadie.</summary>
    public bool HasConflict => Enabled && _conflict is not null;

    // ---------- Perfil de OpenRGB al dejar de controlar ----------

    public const string NoProfile = "No hacer nada";

    /// <summary>«No hacer nada» y los perfiles guardados en OpenRGB.</summary>
    public ObservableCollection<string> ProfileChoices { get; } = [NoProfile];

    /// <summary>OpenRGB está conectado pero no tiene perfiles guardados.</summary>
    public bool NoProfiles => _connected && ProfileChoices.Count <= 1;

    /// <summary>Perfil que se carga al desactivar las luces («No hacer nada» si no hay ninguno elegido).</summary>
    public string RestoreProfileChoice
    {
        get => _settings.RestoreProfile ?? NoProfile;
        set
        {
            // Al cambiar la lista, el desplegable manda un null que no es una elección del usuario.
            if (value is null)
                return;
            string? profile = value == NoProfile ? null : value;
            if (_settings.RestoreProfile == profile)
                return;
            _settings.RestoreProfile = profile;
            OnPropertyChanged();
            Edited(immediate: true);
        }
    }

    private void UpdateProfiles(string[] profiles)
    {
        var wanted = new List<string> { NoProfile };
        wanted.AddRange(profiles);
        // El elegido se conserva en la lista aunque OpenRGB no esté conectado.
        if (_settings.RestoreProfile is { } current && !wanted.Contains(current))
            wanted.Add(current);
        string key = string.Join('\n', wanted);
        if (key == _profilesKey)
            return;
        _profilesKey = key;
        ProfileChoices.Clear();
        foreach (var name in wanted)
            ProfileChoices.Add(name);
        OnPropertyChanged(nameof(RestoreProfileChoice));
        OnPropertyChanged(nameof(NoProfiles));
    }

    /// <summary>Cada pocos segundos mira si hay otro programa de luces abierto.</summary>
    private void CheckConflicts()
    {
        if (DateTime.UtcNow - _lastConflictCheck < TimeSpan.FromSeconds(5))
            return;
        _lastConflictCheck = DateTime.UtcNow;
        Conflict = ConflictingPrograms.Describe(ConflictingPrograms.FindRunning());
    }

    /// <summary>Ajuste general: lo siguen los dispositivos sin ajuste propio.</summary>
    public LightingEffectEditor General { get; }

    // ---------- Panel de un dispositivo ----------

    /// <summary>Ajuste propio del dispositivo abierto en el panel.</summary>
    public LightingEffectEditor DeviceEditor { get; }

    public LightingDeviceRow? EditingDevice
    {
        get => _editingDevice;
        private set
        {
            if (!Set(ref _editingDevice, value))
                return;
            DeviceEditor.SetHardwareModes(value?.HardwareModes ?? []);
            if (value is not null)
                DeviceEditor.Load(_settings.EffectFor(value.Key));
            UpdateEditorTemperatures();
            OnPropertyChanged(nameof(IsDrawerOpen));
            OnPropertyChanged(nameof(EditingIsCustom));
            OnPropertyChanged(nameof(EditingFollowsGeneral));
        }
    }

    public bool IsDrawerOpen => _editingDevice is not null;

    /// <summary>Si el dispositivo abierto tiene ajuste propio. Al activarlo empieza con una copia del general.</summary>
    public bool EditingIsCustom
    {
        get => _editingDevice is { } row && _settings.IsCustom(row.Key);
        set
        {
            if (_editingDevice is not { } row || value == EditingIsCustom)
                return;
            if (value)
                _settings.Customize(row.Key);
            else
                _settings.ResetToGeneral(row.Key);
            var effect = _settings.EffectFor(row.Key);
            DeviceEditor.Load(effect);
            row.SetCustom(value, effect.Mode);
            UpdateEditorTemperatures();
            OnPropertyChanged();
            OnPropertyChanged(nameof(EditingFollowsGeneral));
            Edited(immediate: true);
        }
    }

    public bool EditingFollowsGeneral
    {
        get => !EditingIsCustom;
        set => EditingIsCustom = !value;
    }

    public RelayCommand CloseDrawerCommand { get; }
    public RelayCommand ResetDeviceCommand { get; }

    public void OpenDevice(LightingDeviceRow row) => EditingDevice = row;

    // ---------- Vista previa y dispositivos ----------

    public Brush PreviewBrush { get => _previewBrush; private set => Set(ref _previewBrush, value); }
    public string PreviewText { get => _previewText; private set => Set(ref _previewText, value); }

    public ObservableCollection<LightingDeviceRow> Devices { get; } = [];
    public bool HasDevices => Devices.Count > 0;
    public RelayCommand RescanCommand { get; }

    // ---------- Ciclo ----------

    public async Task<int?> RefreshAsync()
    {
        var status = await LightingClient.GetStatusAsync();
        CheckConflicts();
        Apply(status);
        if (OpenRgbLauncher.EnsureRunning(status))
            Note = "Abriendo OpenRGB…";
        return 1000;
    }

    private void Apply(LightingStatus? status)
    {
        ServiceUp = status is not null;
        if (status is null)
        {
            Connected = false;
            Note = "El servicio de Aethervents no está en marcha.";
            return;
        }

        Connected = status.Connected;
        Note = status.Note;
        ServerText = status.Connected ? $"Conectado a {status.ServerName}" : "Sin conexión con OpenRGB";
        _cpu = status.CpuTemperature;
        _gpu = status.GpuTemperature;

        // Lo que diga el servicio, salvo justo después de un cambio del usuario.
        bool editing = DateTime.UtcNow - _lastEdit < EditHold || _debounce.IsEnabled;
        if (!editing)
            ApplySettings(status.Settings);
        if (status.Profiles is { } profiles)
            UpdateProfiles(profiles);
        UpdateEditorTemperatures();

        PreviewBrush = status.CurrentColor is { } hex ? LightingEffectEditor.ToBrush(hex) : Brushes.Transparent;
        PreviewText = !status.Settings.Enabled ? "Desactivada"
            : !status.Connected ? "Sin conexión"
            : status.Settings.Mode == LightingMode.Temperature && status.Temperature is { } temp
                ? $"{temp:0} °C · {status.CurrentColor}"
                : status.CurrentColor ?? "";

        string devicesKey = string.Join('|', status.Devices.Select(d => d.Key));
        if (devicesKey != _devicesKey)
        {
            _devicesKey = devicesKey;
            string? openKey = _editingDevice?.Key;
            Devices.Clear();
            foreach (var d in status.Devices)
                Devices.Add(new LightingDeviceRow(this, d));
            OnPropertyChanged(nameof(HasDevices));
            // El panel abierto pasa a la fila nueva del mismo dispositivo (o se cierra si ya no está).
            if (openKey is not null)
                EditingDevice = Devices.FirstOrDefault(r => r.Key == openKey);
        }
        else
        {
            foreach (var row in Devices)
                if (status.Devices.FirstOrDefault(d => d.Key == row.Key) is { } info)
                    row.Update(info, includeEnabled: !editing);
        }

        if (_pendingOpenKey is not null && Devices.FirstOrDefault(r => r.Key == _pendingOpenKey) is { } pending)
        {
            _pendingOpenKey = null;
            EditingDevice = pending;
        }
    }

    private void ApplySettings(LightingSettings settings)
    {
        _settings = settings.Clone();
        General.Load(_settings.General);
        if (_editingDevice is { } row)
            DeviceEditor.Load(_settings.EffectFor(row.Key));
        foreach (var name in new[]
                 {
                     nameof(Enabled), nameof(NotConnected), nameof(HasConflict), nameof(RestoreProfileChoice),
                     nameof(EditingIsCustom), nameof(EditingFollowsGeneral),
                 })
            OnPropertyChanged(name);
    }

    private void UpdateEditorTemperatures()
    {
        General.Temperature = LightingEffects.Temperature(_settings.Source, _cpu, _gpu) ?? double.NaN;
        if (_editingDevice is { } row)
            DeviceEditor.Temperature = LightingEffects.Temperature(_settings.EffectFor(row.Key).Source, _cpu, _gpu) ?? double.NaN;
    }

    // ---------- Ediciones ----------

    public void DeviceToggled(LightingDeviceRow row)
    {
        var list = row.IsRam ? _settings.ExtraDevices : _settings.DisabledDevices;
        bool add = row.IsRam ? row.IsEnabled : !row.IsEnabled;
        list.Remove(row.Key);
        if (add)
            list.Add(row.Key);
        Edited(immediate: true);
    }

    private void Edited(bool immediate = false)
    {
        _lastEdit = DateTime.UtcNow;
        Error = null;
        _debounce.Stop();
        if (immediate)
            _ = SaveAsync();
        else
            _debounce.Start();
    }

    private async Task SaveAsync()
    {
        var result = await LightingClient.SetAsync(_settings.Clone());
        _lastEdit = DateTime.UtcNow;
        if (result.Error is not null)
            Error = result.Error;
        else
            Apply(result.Status);
    }
}
