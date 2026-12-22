using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Alerts;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Settings;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>C7: un bloque en la columna de la izquierda de Ajustes.</summary>
public sealed class SettingsNavItem(SettingsSection section, Action<SettingsNavItem> onChecked) : ObservableObject
{
    private bool _isChecked;

    public string Id => section.Id;
    public string Title => section.Title;
    public string Glyph => section.Glyph;
    public string Description => section.Description;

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

public sealed record AccentPreset(string Name, string Hex)
{
    public Brush Brush { get; } = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Hex));
}

/// <summary>
/// Pantalla de Ajustes. Los cambios de apariencia se ven al momento; se guardan con el botón Guardar.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly UiSettings _ui;
    private ServiceSettings? _service;
    private string _accentHex;
    private string _accentError = "";
    private string _saveMessage = "";
    private bool _isSaving;

    public SettingsViewModel()
    {
        _ui = Clone(App.UiSettings);
        _accentHex = _ui.AccentColor;
        SaveCommand = new RelayCommand(async _ => await SaveAsync(), _ => !_isSaving);
        SelectAccentCommand = new RelayCommand(p => { if (p is string hex) AccentHex = hex; });
        OpenRepositoryCommand = new RelayCommand(_ => OpenRepository());
        RefreshActivityCommand = new RelayCommand(_ => _ = LoadActivityAsync());
        _ = LoadActivityAsync();
        OpenFirstRunCommand = new RelayCommand(_ => MainViewModel.Current?.ShowFirstRun());
        ResetAlertsCommand = new RelayCommand(_ => ResetAlerts());
        ClearAlertsCommand = new RelayCommand(_ => { AlertLogService.Clear(); OnAlertLogChanged(); }, _ => HasRecentAlerts);
        CheckUpdatesCommand = new RelayCommand(_ => _ = CheckUpdatesAsync(), _ => !_updateBusy);
        InstallUpdateCommand = new RelayCommand(_ => _ = InstallUpdateAsync(), _ => !_updateBusy && _latest is not null);
        _ = LoadServiceSettingsAsync();
        Sections = [.. SettingsSections.All.Select(s => new SettingsNavItem(s, OnSectionChosen))];
        _section = Sections[0];
        _section.IsChecked = true;
    }

    // ---------- Bloques (C7) ----------

    private SettingsNavItem _section;

    public IReadOnlyList<SettingsNavItem> Sections { get; }
    public SettingsNavItem Section => _section;
    public bool IsGeneral => _section.Id == SettingsSections.General;
    public bool IsAlerts => _section.Id == SettingsSections.Alerts;
    public bool IsSensors => _section.Id == SettingsSections.Sensors;
    public bool IsLog => _section.Id == SettingsSections.Log;
    public bool IsAbout => _section.Id == SettingsSections.About;

    private void OnSectionChosen(SettingsNavItem item)
    {
        if (ReferenceEquals(item, _section))
            return;
        _section = item;
        foreach (var other in Sections)
            if (!ReferenceEquals(other, item))
                other.IsChecked = false;
        OnPropertyChanged(nameof(Section));
        OnPropertyChanged(nameof(IsGeneral));
        OnPropertyChanged(nameof(IsAlerts));
        OnPropertyChanged(nameof(IsSensors));
        OnPropertyChanged(nameof(IsLog));
        OnPropertyChanged(nameof(IsAbout));
    }

    public IReadOnlyList<AccentPreset> AccentPresets { get; } =
    [
        new("Azul", "#2B8CF0"),
        new("Cian", "#22C3E6"),
        new("Violeta", "#8B5CF6"),
        new("Verde", "#22C55E"),
        new("Naranja", "#F59E0B"),
        new("Rosa", "#EC4899"),
    ];

    public RelayCommand SaveCommand { get; }

    public RelayCommand SelectAccentCommand { get; }

    public RelayCommand OpenRepositoryCommand { get; }
    public RelayCommand OpenFirstRunCommand { get; }

    public const string RepositoryUrl = "https://github.com/alexcorrea2001-Lemon/Aethervents";

    public string VersionText { get; } = "Aethervents " + ReadVersion();

    // ---------- Actualizaciones ----------

    private bool _updateBusy;
    private Aethervents.Core.Updates.ReleaseInfo? _latest;
    private string _updateText = "Pulsa «Buscar actualizaciones» para ver si hay una versión nueva. Solo entonces se conecta a GitHub.";

    public RelayCommand CheckUpdatesCommand { get; }
    public RelayCommand InstallUpdateCommand { get; }
    public string UpdateText { get => _updateText; private set => Set(ref _updateText, value); }
    public bool UpdateAvailable => _latest is not null;

    private void SetUpdateBusy(bool busy)
    {
        _updateBusy = busy;
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private async Task CheckUpdatesAsync()
    {
        SetUpdateBusy(true);
        UpdateText = "Buscando…";
        var (release, error) = await Updater.GetLatestAsync();
        string current = ReadVersion();
        _latest = release is not null && Aethervents.Core.Updates.UpdateCheck.IsNewer(current, release.Tag) ? release : null;
        UpdateText = error
            ?? (_latest is not null
                ? $"Hay una versión nueva: {Aethervents.Core.Updates.UpdateCheck.ParseVersion(_latest.Tag)} (tienes la {current})."
                : $"Tienes la última versión ({current}).");
        OnPropertyChanged(nameof(UpdateAvailable));
        SetUpdateBusy(false);
    }

    private async Task InstallUpdateAsync()
    {
        if (_latest is not { } release)
            return;
        SetUpdateBusy(true);
        var progress = new Progress<int>(p => UpdateText = $"Descargando… {p} %");
        string? error = await Updater.DownloadAndRunAsync(release, progress);
        if (error is not null)
        {
            UpdateText = error;
            SetUpdateBusy(false);
            return;
        }
        // El instalador cierra Aethervents, se actualiza y la vuelve a abrir. Los ventiladores no se tocan.
        UpdateText = "Instalando… Aethervents se cerrará y volverá a abrirse sola.";
        await Task.Delay(1500);
        App.Current.ExitApplication();
    }

    /// <summary>Ajustes > Rendimiento.</summary>
    public PerformanceViewModel Performance { get; } = new(ReadVersion());

    // Apariencia ----------------------------------------------------------

    public bool IsDarkTheme
    {
        get => _ui.Theme == AppTheme.Dark;
        set { if (value) SetTheme(AppTheme.Dark); }
    }

    public bool IsLightTheme
    {
        get => _ui.Theme == AppTheme.Light;
        set { if (value) SetTheme(AppTheme.Light); }
    }

    public string AccentHex
    {
        get => _accentHex;
        set
        {
            if (!Set(ref _accentHex, value))
                return;
            if (ColorHex.IsValid(value))
            {
                _ui.AccentColor = value.ToUpperInvariant();
                ThemeManager.ApplyAccent(_ui.AccentColor);
                AccentError = "";
            }
            else
            {
                AccentError = "Usa el formato #RRGGBB, por ejemplo #2B8CF0.";
            }
        }
    }

    public string AccentError
    {
        get => _accentError;
        private set => Set(ref _accentError, value);
    }

    // Inicio y comportamiento ---------------------------------------------

    public bool StartWithWindows
    {
        get => _ui.StartWithWindows;
        set { _ui.StartWithWindows = value; OnPropertyChanged(); }
    }

    public bool CloseToTray
    {
        get => _ui.CloseBehavior == CloseBehavior.MinimizeToTray;
        set { if (value) SetCloseBehavior(CloseBehavior.MinimizeToTray); }
    }

    public bool CloseExits
    {
        get => _ui.CloseBehavior == CloseBehavior.Exit;
        set { if (value) SetCloseBehavior(CloseBehavior.Exit); }
    }

    public bool Notifications
    {
        get => _ui.Notifications;
        set { _ui.Notifications = value; OnPropertyChanged(); }
    }

    // Cuándo avisar (también decide la línea «Todo en orden» del Inicio) -------

    public double CpuHot
    {
        get => _ui.Alerts.CpuHot;
        set { _ui.Alerts.CpuHot = (float)Math.Round(value); OnPropertyChanged(); }
    }

    public double GpuHot
    {
        get => _ui.Alerts.GpuHot;
        set { _ui.Alerts.GpuHot = (float)Math.Round(value); OnPropertyChanged(); }
    }

    public double PumpLowRpm
    {
        get => _ui.Alerts.PumpLowRpm;
        set { _ui.Alerts.PumpLowRpm = (float)(Math.Round(value / 50) * 50); OnPropertyChanged(); }
    }

    public bool AlertFanStopped
    {
        get => _ui.Alerts.FanStopped;
        set { _ui.Alerts.FanStopped = value; OnPropertyChanged(); }
    }

    public bool AlertServiceDown
    {
        get => _ui.Alerts.ServiceDown;
        set { _ui.Alerts.ServiceDown = value; OnPropertyChanged(); }
    }

    public double MinCpuHot => AlertSettings.MinCpuHot;
    public double MaxCpuHot => AlertSettings.MaxCpuHot;
    public double MinGpuHot => AlertSettings.MinGpuHot;
    public double MaxGpuHot => AlertSettings.MaxGpuHot;
    public double MinPumpLowRpm => AlertSettings.MinPumpLowRpm;
    public double MaxPumpLowRpm => AlertSettings.MaxPumpLowRpm;

    private void ResetAlerts()
    {
        _ui.Alerts = new AlertSettings { FanStopped = _ui.Alerts.FanStopped, ServiceDown = _ui.Alerts.ServiceDown };
        OnPropertyChanged(nameof(CpuHot));
        OnPropertyChanged(nameof(GpuHot));
        OnPropertyChanged(nameof(PumpLowRpm));
    }

    /// <summary>Un aviso de la lista «Últimos avisos».</summary>
    public sealed record RecentAlert(string When, string Title, string Message);

    // ---------- Actividad (D3) ----------

    public sealed record ActivityItem(string When, string Text);

    private IReadOnlyList<ActivityItem> _activity = [];
    private string _activityHint = "Cargando…";

    /// <summary>Lo que ha hecho el servicio, del más nuevo al más viejo.</summary>
    public IReadOnlyList<ActivityItem> Activity
    {
        get => _activity;
        private set
        {
            if (Set(ref _activity, value))
                OnPropertyChanged(nameof(HasActivity));
        }
    }

    public bool HasActivity => _activity.Count > 0;

    /// <summary>Texto cuando la lista está vacía: cargando, sin servicio o sin sucesos.</summary>
    public string ActivityHint { get => _activityHint; private set => Set(ref _activityHint, value); }

    public RelayCommand RefreshActivityCommand { get; }

    private async Task LoadActivityAsync()
    {
        var log = await ActivityClient.GetAsync();
        var now = DateTimeOffset.UtcNow;
        var offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);
        Activity = log?.Entries.Take(30).Select(e => new ActivityItem(AlertLog.When(e.At, now, offset), e.Text)).ToArray() ?? [];
        ActivityHint = log is null ? "El servicio no responde: no se puede ver la actividad."
            : HasActivity ? "" : "Nada todavía.";
    }

    public IReadOnlyList<RecentAlert> RecentAlerts => AlertLogService.Current.Entries
        .Select(e => new RecentAlert(AlertLog.When(e.At, DateTimeOffset.UtcNow, TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow)), e.Title, e.Message))
        .ToList();

    public bool HasRecentAlerts => AlertLogService.Current.Entries.Count > 0;
    public bool NoRecentAlerts => !HasRecentAlerts;

    private void OnAlertLogChanged()
    {
        OnPropertyChanged(nameof(RecentAlerts));
        OnPropertyChanged(nameof(HasRecentAlerts));
        OnPropertyChanged(nameof(NoRecentAlerts));
    }

    public RelayCommand ResetAlertsCommand { get; }
    public RelayCommand ClearAlertsCommand { get; }

    // Monitorización (ajustes del servicio) ---------------------------------

    public bool ServiceAvailable => _service is not null;

    public string ServiceNotice => ServiceAvailable
        ? ""
        : "El servicio de Aethervents no está disponible: este ajuste no se puede cambiar ahora.";

    public Visibility ServiceWarningVisibility => ServiceAvailable ? Visibility.Collapsed : Visibility.Visible;

    public double SensorIntervalSeconds
    {
        get => (_service?.SensorIntervalMs ?? 2000) / 1000.0;
        set
        {
            if (_service is null)
                return;
            _service.SensorIntervalMs = (int)Math.Round(value) * 1000;
            OnPropertyChanged();
        }
    }

    /// <summary>H2: las luces parpadean en rojo si pasa algo grave.</summary>
    public bool LightsAlert
    {
        get => _service?.LightsAlert ?? false;
        set
        {
            if (_service is null)
                return;
            _service.LightsAlert = value;
            OnPropertyChanged();
        }
    }

    // Guardado -------------------------------------------------------------

    public string SaveMessage
    {
        get => _saveMessage;
        private set => Set(ref _saveMessage, value);
    }

    private async Task SaveAsync()
    {
        _isSaving = true;
        try
        {
            try
            {
                // Lo que Ajustes no edita puede haber cambiado mientras estaba abierto: no se pisa con la copia vieja.
                _ui.OpenRgbPath = App.UiSettings.OpenRgbPath;
                _ui.FirstRunDone = App.UiSettings.FirstRunDone;
                App.UiStore.Save(_ui);
                App.UiSettings = Clone(_ui);
                StartupRegistration.Set(_ui.StartWithWindows);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SaveMessage = "No se pudieron guardar los ajustes: " + ex.Message;
                return;
            }

            if (_service is not null)
            {
                try
                {
                    var payload = IpcPayload.From(_service, AetherventsJson.Default.ServiceSettings);
                    var response = await IpcClient.SendAsync(IpcMessageTypes.SettingsSet, payload, TimeSpan.FromSeconds(2));
                    if (!response.Ok)
                    {
                        SaveMessage = "Ajustes de la aplicación guardados. El servicio rechazó los suyos: " + response.Error;
                        return;
                    }
                    _service = IpcPayload.Read(response.Payload, AetherventsJson.Default.ServiceSettings);
                    OnPropertyChanged(nameof(SensorIntervalSeconds));
                }
                catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
                {
                    SaveMessage = "Ajustes de la aplicación guardados. No se pudo contactar con el servicio.";
                    return;
                }
            }

            SaveMessage = "Ajustes guardados.";
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task LoadServiceSettingsAsync()
    {
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.SettingsGet, null, TimeSpan.FromSeconds(1));
            if (response.Ok)
                _service = IpcPayload.Read(response.Payload, AetherventsJson.Default.ServiceSettings);
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            _service = null;
        }

        OnPropertyChanged(nameof(ServiceAvailable));
        OnPropertyChanged(nameof(ServiceNotice));
        OnPropertyChanged(nameof(ServiceWarningVisibility));
        OnPropertyChanged(nameof(LightsAlert));
        OnPropertyChanged(nameof(SensorIntervalSeconds));
    }

    private void OpenRepository()
    {
        try
        {
            Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SaveMessage = "No se pudo abrir el navegador.";
        }
    }

    private static string ReadVersion()
    {
        var info = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = info.IndexOf('+');
        return plus >= 0 ? info[..plus] : info;
    }

    private void SetTheme(AppTheme theme)
    {
        _ui.Theme = theme;
        ThemeManager.ApplyTheme(theme);
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
    }

    private void SetCloseBehavior(CloseBehavior behavior)
    {
        _ui.CloseBehavior = behavior;
        OnPropertyChanged(nameof(CloseToTray));
        OnPropertyChanged(nameof(CloseExits));
    }

    private static UiSettings Clone(UiSettings source) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(source, SettingsJson.Default.UiSettings),
            SettingsJson.Default.UiSettings) ?? new UiSettings();
}
