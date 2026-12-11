using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using Aethervents.Core.Lighting;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Ficha de un modo: la opción, un texto corto y un degradado que lo representa.</summary>
public sealed record ModeItem(ChoiceOption<LightingMode> Option, string Sub, Brush Sample);

/// <summary>Muestra de color que se puede pulsar.</summary>
public sealed record SwatchItem(string Hex, Brush Brush, RelayCommand PickCommand);

/// <summary>Un tramo del modo Temperatura en el editor.</summary>
public sealed class BandRowViewModel : ObservableObject
{
    private readonly LightingViewModel _owner;
    private string _upToText;
    private string _colorHex;

    public BandRowViewModel(LightingViewModel owner, TemperatureBand band, bool isLast, string fromText)
    {
        _owner = owner;
        IsLast = isLast;
        FromText = fromText;
        _upToText = band.UpTo is { } t ? t.ToString("0", CultureInfo.InvariantCulture) : "";
        _colorHex = band.Color;
        RemoveCommand = new RelayCommand(_ => _owner.RemoveBand(this), _ => !IsLast);
        Swatches = LightingViewModel.BandPresets
            .Select(hex => new SwatchItem(hex, LightingViewModel.ToBrush(hex), new RelayCommand(_ => ColorHex = hex)))
            .ToArray();
    }

    public bool IsLast { get; }
    public bool HasLimit => !IsLast;

    /// <summary>«Desde 60 °C» (o «Menos de» en el primero).</summary>
    public string FromText { get; }

    public RelayCommand RemoveCommand { get; }
    public IReadOnlyList<SwatchItem> Swatches { get; }

    /// <summary>Límite superior en °C (sin incluir). Vacío en el último tramo.</summary>
    public string UpToText
    {
        get => _upToText;
        set
        {
            if (Set(ref _upToText, value))
                _owner.BandsEdited(commitOrder: false);
        }
    }

    public string ColorHex
    {
        get => _colorHex;
        set
        {
            if (!Set(ref _colorHex, value))
                return;
            OnPropertyChanged(nameof(Brush));
            if (RgbColor.TryParse(value) is not null)
                _owner.BandsEdited(commitOrder: false);
        }
    }

    public Brush Brush => LightingViewModel.ToBrush(_colorHex);

    public TemperatureBand? ToBand()
    {
        if (RgbColor.TryParse(_colorHex) is not { } color)
            return null;
        if (IsLast)
            return new TemperatureBand { UpTo = null, Color = color.ToHex() };
        return float.TryParse(_upToText.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float t)
            ? new TemperatureBand { UpTo = t, Color = color.ToHex() }
            : null;
    }
}

/// <summary>Un dispositivo de OpenRGB con su interruptor.</summary>
public sealed class LightingDeviceRow : ObservableObject
{
    private readonly LightingViewModel _owner;
    private bool _isEnabled;

    public LightingDeviceRow(LightingViewModel owner, LightingDeviceInfo info)
    {
        _owner = owner;
        Key = info.Key;
        Name = info.Name;
        TypeName = info.TypeName;
        Detail = $"{info.TypeName} · {info.Leds} LED" + (info.Zones > 1 ? $" en {info.Zones} zonas" : "");
        Supported = info.Supported;
        IsRam = info.TypeName == OpenRgbProtocol.TypeName(1);
        _isEnabled = info.Enabled;
    }

    public string Key { get; }
    public string Name { get; }
    public string TypeName { get; }
    public string Detail { get; }
    public bool Supported { get; }
    public bool IsRam { get; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (Set(ref _isEnabled, value))
                _owner.DeviceToggled(this);
        }
    }

    public void SetSilently(bool value)
    {
        _isEnabled = value;
        OnPropertyChanged(nameof(IsEnabled));
    }
}

/// <summary>
/// Iluminación: activar, modo, color, brillo, velocidad, tramos de temperatura y dispositivos.
/// Los cambios se envían al servicio al poco de hacerlos (los deslizadores no mandan cada píxel).
/// </summary>
public sealed class LightingViewModel : ObservableObject
{
    private static readonly TimeSpan EditHold = TimeSpan.FromSeconds(2);

    /// <summary>Colores rápidos para el modo Estático y Respiración.</summary>
    public static readonly string[] Presets =
    [
        "#FFFFFF", "#EF4444", "#F97316", "#FACC15", "#22C55E", "#14B8A6",
        "#06B6D4", "#3B82F6", "#6366F1", "#8B5CF6", "#D946EF", "#EC4899",
    ];

    /// <summary>Colores rápidos de los tramos.</summary>
    public static readonly string[] BandPresets = ["#3B82F6", "#22C55E", "#FACC15", "#F97316", "#EF4444", "#8B5CF6"];

    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private LightingSettings _settings = new();
    private DateTime _lastEdit = DateTime.MinValue;
    private bool _updating;
    private bool _serviceUp;
    private bool _connected;
    private string? _note;
    private string? _error;
    private string _serverText = "";
    private string _colorHex = "#8B5CF6";
    private double _hue;
    private Brush _previewBrush = Brushes.Transparent;
    private string _previewText = "";
    private double _temperature = double.NaN;
    private IReadOnlyList<TemperatureBand> _bandsView = [];
    private string _bandsKey = "";
    private string _devicesKey = "";
    private string? _openRgbPath = App.UiSettings.OpenRgbPath;

    public LightingViewModel()
    {
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await SaveAsync();
        };

        ModeOptions = Enum.GetValues<LightingMode>()
            .Select(m => new ChoiceOption<LightingMode>(LightingEffects.ModeName(m), m, OnModeChosen))
            .ToArray();
        ModeItems = ModeOptions.Select(o => new ModeItem(o, o.Value switch
        {
            LightingMode.Off => "Todo apagado",
            LightingMode.Static => "Un color fijo",
            LightingMode.Breathing => "Sube y baja",
            LightingMode.Rainbow => "Todos los colores",
            _ => "Según el calor",
        }, Sample(o.Value))).ToArray();
        SourceOptions = Enum.GetValues<LightingSource>()
            .Select(s => new ChoiceOption<LightingSource>(LightingEffects.SourceName(s), s, OnSourceChosen))
            .ToArray();
        Swatches = Presets.Select(hex => new SwatchItem(hex, ToBrush(hex), new RelayCommand(_ => ColorHex = hex))).ToArray();

        AddBandCommand = new RelayCommand(_ => AddBand(), _ => Bands.Count < LightingSettings.MaxBands);
        ResetBandsCommand = new RelayCommand(_ =>
        {
            _settings.Bands = LightingSettings.DefaultBands();
            RebuildBands(force: true);
            Edited();
        });
        RescanCommand = new RelayCommand(async _ => Apply((await LightingClient.RescanAsync()).Status));
        BrowseCommand = new RelayCommand(_ => Browse());
        LaunchCommand = new RelayCommand(_ =>
        {
            if (!string.IsNullOrEmpty(OpenRgbPath) && File.Exists(OpenRgbPath))
                Error = OpenRgbLauncher.Launch(OpenRgbPath) ? null : "No se pudo abrir OpenRGB.";
        });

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
                OnPropertyChanged(nameof(NotConnected));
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
            Edited(immediate: true);
        }
    }

    public IReadOnlyList<ChoiceOption<LightingMode>> ModeOptions { get; }
    public IReadOnlyList<ModeItem> ModeItems { get; }
    public IReadOnlyList<ChoiceOption<LightingSource>> SourceOptions { get; }
    public IReadOnlyList<SwatchItem> Swatches { get; }

    public LightingMode Mode => _settings.Mode;
    public bool ShowColor => Mode is LightingMode.Static or LightingMode.Breathing;
    public bool ShowSpeed => Mode is LightingMode.Breathing or LightingMode.Rainbow;
    public bool ShowTemperature => Mode == LightingMode.Temperature;
    public bool ShowBrightness => Mode != LightingMode.Off;

    public string ModeHint => Mode switch
    {
        LightingMode.Off => "Todas las luces apagadas.",
        LightingMode.Static => "Un color fijo en todos los dispositivos activados.",
        LightingMode.Breathing => "El color sube y baja de brillo, sin llegar a apagarse.",
        LightingMode.Rainbow => "Recorre todos los colores, a la vez en todos los dispositivos.",
        _ => "El color cambia con la temperatura: cada tramo tiene el suyo.",
    };

    /// <summary>Color en «#RRGGBB». Se aplica en cuanto es válido.</summary>
    public string ColorHex
    {
        get => _colorHex;
        set
        {
            if (!Set(ref _colorHex, value))
                return;
            if (RgbColor.TryParse(value) is not { } color)
                return;
            _settings.Color = color.ToHex();
            _hue = color.ToHsv().Hue;
            OnPropertyChanged(nameof(Hue));
            OnPropertyChanged(nameof(ColorBrush));
            Edited();
        }
    }

    public Brush ColorBrush => ToBrush(_settings.Color);

    /// <summary>Tono (0–360) del deslizador de colores; da un color puro.</summary>
    public double Hue
    {
        get => _hue;
        set
        {
            if (Math.Abs(_hue - value) < 0.5)
                return;
            _hue = value;
            OnPropertyChanged();
            var color = RgbColor.FromHsv(value, 1, 1);
            _settings.Color = color.ToHex();
            _colorHex = _settings.Color;
            OnPropertyChanged(nameof(ColorHex));
            OnPropertyChanged(nameof(ColorBrush));
            Edited();
        }
    }

    public int Brightness
    {
        get => _settings.Brightness;
        set
        {
            if (_settings.Brightness == value)
                return;
            _settings.Brightness = Math.Clamp(value, 0, 100);
            OnPropertyChanged();
            OnPropertyChanged(nameof(BrightnessText));
            Edited();
        }
    }

    public string BrightnessText => $"{_settings.Brightness} %";

    public int Speed
    {
        get => _settings.Speed;
        set
        {
            if (_settings.Speed == value)
                return;
            _settings.Speed = Math.Clamp(value, 1, 10);
            OnPropertyChanged();
            Edited();
        }
    }

    public bool SmoothBands
    {
        get => _settings.SmoothBands;
        set
        {
            if (_settings.SmoothBands == value)
                return;
            _settings.SmoothBands = value;
            OnPropertyChanged();
            Edited();
        }
    }

    public ObservableCollection<BandRowViewModel> Bands { get; } = [];

    /// <summary>Los tramos tal como se aplican, para la barra.</summary>
    public IReadOnlyList<TemperatureBand> BandsView { get => _bandsView; private set => Set(ref _bandsView, value); }

    public RelayCommand AddBandCommand { get; }
    public RelayCommand ResetBandsCommand { get; }

    // ---------- Vista previa y dispositivos ----------

    public Brush PreviewBrush { get => _previewBrush; private set => Set(ref _previewBrush, value); }
    public string PreviewText { get => _previewText; private set => Set(ref _previewText, value); }

    /// <summary>Temperatura que sigue el modo Temperatura (NaN sin lectura).</summary>
    public double Temperature { get => _temperature; private set => Set(ref _temperature, value); }

    public ObservableCollection<LightingDeviceRow> Devices { get; } = [];
    public bool HasDevices => Devices.Count > 0;
    public RelayCommand RescanCommand { get; }

    // ---------- OpenRGB ----------

    public string? OpenRgbPath
    {
        get => _openRgbPath;
        set
        {
            if (!Set(ref _openRgbPath, value))
                return;
            App.UiSettings.OpenRgbPath = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            try
            {
                App.UiStore.Save(App.UiSettings);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Error = "No se pudo guardar la ruta de OpenRGB: " + ex.Message;
            }
            OnPropertyChanged(nameof(HasOpenRgbPath));
        }
    }

    public bool HasOpenRgbPath => !string.IsNullOrEmpty(OpenRgbPath) && File.Exists(OpenRgbPath);
    public RelayCommand BrowseCommand { get; }
    public RelayCommand LaunchCommand { get; }

    // ---------- Ciclo ----------

    public async Task<int?> RefreshAsync()
    {
        var status = await LightingClient.GetStatusAsync();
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
        Temperature = status.Temperature is { } t ? t : double.NaN;

        // Lo que diga el servicio, salvo justo después de un cambio del usuario.
        if (DateTime.UtcNow - _lastEdit >= EditHold && !_debounce.IsEnabled)
            ApplySettings(status.Settings);

        PreviewBrush = status.CurrentColor is { } hex ? ToBrush(hex) : Brushes.Transparent;
        PreviewText = !status.Settings.Enabled ? "Desactivada"
            : !status.Connected ? "Sin conexión"
            : status.Settings.Mode == LightingMode.Temperature && status.Temperature is { } temp
                ? $"{temp:0} °C · {status.CurrentColor}"
                : status.CurrentColor ?? "";

        string devicesKey = string.Join('|', status.Devices.Select(d => d.Key));
        if (devicesKey != _devicesKey)
        {
            _devicesKey = devicesKey;
            Devices.Clear();
            foreach (var d in status.Devices)
                Devices.Add(new LightingDeviceRow(this, d));
            OnPropertyChanged(nameof(HasDevices));
        }
        else
        {
            foreach (var row in Devices)
                if (status.Devices.FirstOrDefault(d => d.Key == row.Key) is { } info && DateTime.UtcNow - _lastEdit >= EditHold)
                    row.SetSilently(info.Enabled);
        }
    }

    private void ApplySettings(LightingSettings settings)
    {
        _updating = true;
        _settings = settings.Clone();
        foreach (var o in ModeOptions)
            o.IsChecked = o.Value == _settings.Mode;
        foreach (var o in SourceOptions)
            o.IsChecked = o.Value == _settings.Source;
        if (!string.Equals(_colorHex, _settings.Color, StringComparison.OrdinalIgnoreCase))
        {
            _colorHex = _settings.Color;
            _hue = RgbColor.Parse(_settings.Color, RgbColor.Black).ToHsv().Hue;
        }
        RebuildBands(force: false);
        _updating = false;
        foreach (var name in new[]
                 {
                     nameof(Enabled), nameof(NotConnected), nameof(Mode), nameof(ShowColor), nameof(ShowSpeed),
                     nameof(ShowTemperature), nameof(ShowBrightness), nameof(ModeHint), nameof(ColorHex), nameof(Hue),
                     nameof(ColorBrush), nameof(Brightness), nameof(BrightnessText), nameof(Speed), nameof(SmoothBands),
                 })
            OnPropertyChanged(name);
    }

    private void RebuildBands(bool force)
    {
        string key = string.Join('|', _settings.Bands.Select(b => $"{b.UpTo}:{b.Color}"));
        BandsView = _settings.Bands.Select(b => new TemperatureBand { UpTo = b.UpTo, Color = b.Color }).ToArray();
        if (!force && key == _bandsKey)
            return;
        _bandsKey = key;
        Bands.Clear();
        float? previous = null;
        for (int i = 0; i < _settings.Bands.Count; i++)
        {
            var band = _settings.Bands[i];
            string from = previous is null ? "Hasta" : $"De {previous:0} °C hasta";
            if (i == _settings.Bands.Count - 1)
                from = previous is null ? "Siempre" : $"Desde {previous:0} °C en adelante";
            Bands.Add(new BandRowViewModel(this, band, i == _settings.Bands.Count - 1, from));
            previous = band.UpTo;
        }
    }

    // ---------- Ediciones ----------

    private void OnModeChosen(ChoiceOption<LightingMode> chosen)
    {
        foreach (var o in ModeOptions)
            if (o != chosen)
                o.IsChecked = false;
        if (_updating || _settings.Mode == chosen.Value)
            return;
        _settings.Mode = chosen.Value;
        foreach (var name in new[] { nameof(Mode), nameof(ShowColor), nameof(ShowSpeed), nameof(ShowTemperature), nameof(ShowBrightness), nameof(ModeHint) })
            OnPropertyChanged(name);
        Edited(immediate: true);
    }

    private void OnSourceChosen(ChoiceOption<LightingSource> chosen)
    {
        foreach (var o in SourceOptions)
            if (o != chosen)
                o.IsChecked = false;
        if (_updating || _settings.Source == chosen.Value)
            return;
        _settings.Source = chosen.Value;
        Edited();
    }

    /// <summary>Un tramo cambió: se aplica si todos son válidos (el orden se corrige al guardar).</summary>
    public void BandsEdited(bool commitOrder)
    {
        if (_updating)
            return;
        var bands = Bands.Select(b => b.ToBand()).ToArray();
        if (bands.Any(b => b is null))
            return;
        _settings.Bands = LightingSettings.NormalizeBands(bands!);
        BandsView = _settings.Bands.Select(b => new TemperatureBand { UpTo = b.UpTo, Color = b.Color }).ToArray();
        _bandsKey = string.Join('|', _settings.Bands.Select(b => $"{b.UpTo}:{b.Color}"));
        Edited();
    }

    public void RemoveBand(BandRowViewModel row)
    {
        if (row.IsLast || Bands.Count <= 1)
            return;
        Bands.Remove(row);
        var bands = Bands.Select(b => b.ToBand()).Where(b => b is not null).ToArray();
        _settings.Bands = LightingSettings.NormalizeBands(bands!);
        RebuildBands(force: true);
        Edited();
    }

    private void AddBand()
    {
        if (_settings.Bands.Count >= LightingSettings.MaxBands)
            return;
        // Nuevo límite 10 °C por encima del último con límite (o 50 °C).
        float last = _settings.Bands.Where(b => b.UpTo is not null).Select(b => b.UpTo!.Value).DefaultIfEmpty(40).Max();
        float upTo = Math.Min(last + 10, LightingSettings.MaxBandTemp - 1);
        var bands = _settings.Bands.ToList();
        bands.Insert(bands.Count - 1, new TemperatureBand { UpTo = upTo, Color = "#F97316" });
        _settings.Bands = LightingSettings.NormalizeBands(bands);
        RebuildBands(force: true);
        Edited();
    }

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
        if (_updating)
            return;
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

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Buscar OpenRGB.exe",
            Filter = "OpenRGB|OpenRGB.exe|Programas|*.exe",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() == true)
            OpenRgbPath = dialog.FileName;
    }

    private static Brush Sample(LightingMode mode)
    {
        Color C(string hex) => ((SolidColorBrush)ToBrush(hex)).Color;
        var brush = mode switch
        {
            LightingMode.Off => (Brush)new SolidColorBrush(C("#26272E")),
            LightingMode.Static => new SolidColorBrush(C("#8B5CF6")),
            LightingMode.Breathing => new LinearGradientBrush(C("#1A1030"), C("#8B5CF6"), 0),
            LightingMode.Rainbow => new LinearGradientBrush(new GradientStopCollection
            {
                new(C("#EF4444"), 0), new(C("#FACC15"), 0.25), new(C("#22C55E"), 0.5), new(C("#3B82F6"), 0.75), new(C("#D946EF"), 1),
            }, 0),
            _ => new LinearGradientBrush(new GradientStopCollection
            {
                new(C("#22C55E"), 0), new(C("#FACC15"), 0.55), new(C("#EF4444"), 1),
            }, 0),
        };
        brush.Freeze();
        return brush;
    }

    public static Brush ToBrush(string? hex)
    {
        var c = RgbColor.Parse(hex, RgbColor.Black);
        var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }
}
