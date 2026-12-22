using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using Aethervents.Core.Lighting;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Un dispositivo de OpenRGB con su interruptor, su modo y su color actual.</summary>
public sealed class LightingDeviceRow : ObservableObject
{
    private readonly LightingViewModel _owner;
    private bool _isEnabled;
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

    /// <summary>I5: zonas del dispositivo con su color actual.</summary>
    public IReadOnlyList<LightingZoneInfo> ZoneInfos { get; private set; } = [];

    /// <summary>I6: número de LED del dispositivo y sus nombres en OpenRGB.</summary>
    public int LedCount { get; private set; }
    public IReadOnlyList<string> LedNames { get; private set; } = [];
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

    /// <summary>Modo que lleva ahora.</summary>
    public LightingMode Mode => _mode;

    /// <summary>Color que lleva ahora (transparente si no se le envía nada).</summary>
    public Brush ColorBrush { get => _colorBrush; private set => Set(ref _colorBrush, value); }

    /// <summary>«Arcoíris», «Estático»… o «Sin controlar».</summary>
    public string ModeText => !_isEnabled ? "Sin controlar" : LightingEffects.ModeName(_mode);

    /// <summary>Actualiza con lo que dice el servicio.</summary>
    public void Update(LightingDeviceInfo info, bool includeEnabled)
    {
        if (includeEnabled && _isEnabled != info.Enabled)
        {
            _isEnabled = info.Enabled;
            OnPropertyChanged(nameof(IsEnabled));
        }
        _mode = info.Mode;
        ZoneInfos = info.ZoneList ?? [];
        LedCount = info.Leds;
        LedNames = info.LedNames ?? [];
        OnPropertyChanged(nameof(Mode));
        ColorBrush = info.Enabled && info.CurrentColor is { } hex ? LightingEffectEditor.ToBrush(hex) : Brushes.Transparent;
        OnPropertyChanged(nameof(ModeText));
    }

    /// <summary>Cambio local (antes de que conteste el servicio).</summary>
    public void SetMode(LightingMode mode)
    {
        _mode = mode;
        OnPropertyChanged(nameof(ModeText));
    }
}

/// <summary>
/// Iluminación: activar, dispositivos (cada uno con su ajuste completo) y OpenRGB.
/// Los cambios se envían al servicio al poco de hacerlos (los deslizadores no mandan cada píxel).
/// </summary>
public sealed partial class LightingViewModel : ObservableObject
{
    private static readonly TimeSpan EditHold = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private LightingSettings _settings = new();
    /// <summary>Hasta recibir los ajustes del servicio no se guarda nada: se pisarían con los de fábrica (H5).</summary>
    private readonly Aethervents.Core.Settings.LoadedGate _loaded = new();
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

        DeviceEditor = new LightingEffectEditor(immediate =>
        {
            if (_editingDevice is not { } row)
                return;
            // El primer cambio le da ajuste propio (una copia de lo que llevaba) y sigue desde ahí.
            _settings.Customize(row.Key);
            if (_editingZone is { } zone)
            {
                // I5: se está editando una zona: solo cambia esa zona.
                var zoneEffect = DeviceEditor!.Effect;
                zoneEffect.Zones = null;
                zoneEffect.Leds = null;
                (_settings.Custom[row.Key].Zones ??= new(StringComparer.Ordinal))[zone] = zoneEffect;
                RefreshZoneRows();
                UpdateEditorTemperatures();
                Edited(immediate);
                return;
            }
            var effect = DeviceEditor!.Effect;
            bool toPerLed = effect.Mode == LightingMode.PerLed && _settings.Custom[row.Key].Mode != LightingMode.PerLed;
            // Las zonas no las toca el editor del dispositivo: se conservan las que hay ahora.
            effect.Zones = _settings.Custom[row.Key].Zones;
            effect.Leds = _settings.Custom[row.Key].Leds; // y los colores de cada LED (I6)
            if (toPerLed && effect.Leds is null)
                effect.Leds = CurrentLedColors(); // al pasar a «Por LED», cada LED empieza con el color que tenía
            _settings.Custom[row.Key] = effect;
            row.SetMode(effect.Mode);
            ApplyAllMessage = null;
            RefreshAllModes();
            UpdateEditorTemperatures();
            RefreshZoneRows();
            RefreshLedCells();
            Edited(immediate);
        }, forDevice: true);

        AllModes = LightingEffects.GeneralModes
            .Select(m => new ChoiceOption<LightingMode>(LightingEffects.ModeName(m), m, OnAllModeChosen))
            .ToArray();

        RescanCommand = new RelayCommand(async _ => Apply((await LightingClient.RescanAsync()).Status));
        CloseDrawerCommand = new RelayCommand(_ => EditingDevice = null);
        ApplyToAllCommand = new RelayCommand(_ => ApplyDeviceToAll());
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
    private async Task CheckConflictsAsync()
    {
        if (DateTime.UtcNow - _lastConflictCheck < TimeSpan.FromSeconds(5))
            return;
        _lastConflictCheck = DateTime.UtcNow;
        // Recorrer todos los procesos de Windows tarda: fuera del hilo de la interfaz, para que no dé tirones.
        Conflict = ConflictingPrograms.Describe(await Task.Run(ConflictingPrograms.FindRunning));
    }

    // ---------- Todos los dispositivos ----------

    /// <summary>Los modos comunes, para cambiar todos los dispositivos de una vez.</summary>
    public IReadOnlyList<ChoiceOption<LightingMode>> AllModes { get; }

    private bool _updatingAllModes;

    private void OnAllModeChosen(ChoiceOption<LightingMode> chosen)
    {
        foreach (var o in AllModes)
            if (o != chosen)
                o.IsChecked = false;
        if (_updatingAllModes)
            return;
        _settings.SetAllMode(chosen.Value);
        foreach (var row in Devices)
            row.SetMode(_settings.EffectFor(row.Key).Mode);
        if (_editingDevice is { } editing)
            DeviceEditor.Load(_settings.EffectFor(editing.Key));
        ApplyAllMessage = null;
        UpdateEditorTemperatures();
        Edited(immediate: true);
    }

    /// <summary>Marca el modo que llevan todos los dispositivos controlados (ninguno si no coinciden).</summary>
    private void RefreshAllModes()
    {
        var modes = Devices.Where(d => d.IsEnabled).Select(d => d.Mode).Distinct().ToArray();
        var common = modes.Length == 1 ? modes[0] : Devices.Count == 0 ? _settings.Mode : (LightingMode?)null;
        _updatingAllModes = true;
        foreach (var o in AllModes)
            o.IsChecked = common == o.Value;
        _updatingAllModes = false;
    }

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
            ApplyAllMessage = null;
            DeviceEditor.SetHardwareModes(value?.HardwareModes ?? []);
            DeviceEditor.SetLedCount(value?.LedCount ?? 0);
            ResetZones();
            if (value is not null)
                DeviceEditor.Load(_settings.EffectFor(value.Key));
            UpdateEditorTemperatures();
            RebuildZoneRows();
            ResetLeds();
            RebuildLedCells();
            OnPropertyChanged(nameof(IsDrawerOpen));
        }
    }

    public bool IsDrawerOpen => _editingDevice is not null;

    public RelayCommand CloseDrawerCommand { get; }
    public RelayCommand ApplyToAllCommand { get; }

    private string? _applyAllMessage;

    /// <summary>«Aplicado a 3 dispositivos» tras pulsar «Aplicar a todos».</summary>
    public string? ApplyAllMessage
    {
        get => _applyAllMessage;
        private set
        {
            if (Set(ref _applyAllMessage, value))
                OnPropertyChanged(nameof(HasApplyAllMessage));
        }
    }

    public bool HasApplyAllMessage => !string.IsNullOrEmpty(_applyAllMessage);

    /// <summary>Copia el ajuste del dispositivo abierto a todos los demás.</summary>
    private void ApplyDeviceToAll()
    {
        if (_editingDevice is null)
            return;
        BackToDevice();
        var effect = DeviceEditor.Effect;
        var keys = Devices.Select(r => r.Key).Concat(_settings.Custom.Keys).Distinct().ToArray();
        _settings.ApplyToAll(effect, keys,
            key => Devices.FirstOrDefault(r => r.Key == key)?.HardwareModes.Contains(effect.HardwareMode ?? "") == true);
        foreach (var row in Devices)
            row.SetMode(_settings.EffectFor(row.Key).Mode);
        RefreshAllModes();
        int others = Devices.Count - 1;
        ApplyAllMessage = effect.Mode == LightingMode.Hardware
            ? "Aplicado. Los que no tienen ese efecto se quedan con el color fijo."
            : others <= 0 ? "No hay más dispositivos." : others == 1 ? "Aplicado al otro dispositivo." : $"Aplicado a los otros {others} dispositivos.";
        Edited(immediate: true);
    }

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
        await CheckConflictsAsync();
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
            : status.Devices.FirstOrDefault(d => d.Enabled)?.Mode == LightingMode.Temperature && status.Temperature is { } temp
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

        RebuildZoneRows();
        RebuildLedCells();

        if (_pendingOpenKey is not null && Devices.FirstOrDefault(r => r.Key == _pendingOpenKey) is { } pending)
        {
            _pendingOpenKey = null;
            EditingDevice = pending;
        }
        RefreshAllModes();
    }

    private void ApplySettings(LightingSettings settings)
    {
        _settings = settings.Clone();
        _loaded.MarkLoaded();
        // Ya no hay interruptor general: las luces siempre las controla Aethervents (cada dispositivo tiene el suyo).
        if (!_settings.Enabled)
        {
            _settings.Enabled = true;
            Edited(immediate: true);
        }
        if (_editingDevice is not null)
            LoadEditor();
        foreach (var name in new[] { nameof(Enabled), nameof(NotConnected), nameof(HasConflict), nameof(RestoreProfileChoice) })
            OnPropertyChanged(name);
    }

    private void UpdateEditorTemperatures()
    {
        if (_editingDevice is not null)
            DeviceEditor.Temperature = LightingEffects.Temperature(EditedEffect().Source, _cpu, _gpu) ?? double.NaN;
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
        if (!_loaded.CanSave)
            return;
        var result = await LightingClient.SetAsync(_settings.Clone());
        _lastEdit = DateTime.UtcNow;
        if (result.Error is not null)
            Error = result.Error;
        else
            Apply(result.Status);
    }
}
