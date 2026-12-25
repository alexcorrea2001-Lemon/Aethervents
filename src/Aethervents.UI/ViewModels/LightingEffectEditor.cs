using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.ViewModels;

/// <summary>Ficha de un modo: la opción, un texto corto y un degradado que lo representa.</summary>
public sealed record ModeItem(ChoiceOption<LightingMode> Option, string Sub, Brush Sample);

/// <summary>Muestra de color que se puede pulsar.</summary>
public sealed record SwatchItem(string Hex, Brush Brush, RelayCommand PickCommand)
{
    /// <summary>«Rojo», «Azul»… (o el código, si no tiene nombre).</summary>
    public string Name => Aethervents.Core.Settings.ColorHex.NameOf(Hex);
}

/// <summary>Un tramo del modo Temperatura en el editor.</summary>
public sealed class BandRowViewModel : ObservableObject
{
    private readonly LightingEffectEditor _owner;
    private string _upToText;
    private string _colorHex;
    private bool _isPickerOpen;
    private bool _isCurrent;
    private string _fromText;
    private DateTime _pickerClosedAt = DateTime.MinValue;

    public BandRowViewModel(LightingEffectEditor owner, TemperatureBand band, bool isLast, string fromText)
    {
        _owner = owner;
        IsLast = isLast;
        _fromText = fromText;
        _upToText = band.UpTo is { } t ? t.ToString("0", CultureInfo.InvariantCulture) : "";
        _colorHex = band.Color;
        RemoveCommand = new RelayCommand(_ => _owner.RemoveBand(this), _ => !IsLast);
        // Pulsar el círculo con el panel abierto lo cierra (el panel ya se cerró solo al pulsar fuera: no se reabre).
        TogglePickerCommand = new RelayCommand(_ =>
        {
            if (!IsPickerOpen && DateTime.UtcNow - _pickerClosedAt < TimeSpan.FromMilliseconds(250))
                return;
            IsPickerOpen = !IsPickerOpen;
        });
        Swatches = LightingEffectEditor.BandPresets
            .Select(hex => new SwatchItem(hex, LightingEffectEditor.ToBrush(hex), new RelayCommand(_ => ColorHex = hex)))
            .ToArray();
    }

    public bool IsLast { get; }
    public bool HasLimit => !IsLast;

    /// <summary>Donde empieza el tramo: el límite del anterior («60 °C»), o «—» en el primero. Se actualiza al cambiar límites.</summary>
    public string FromText { get => _fromText; set => Set(ref _fromText, value); }

    /// <summary>La temperatura de ahora cae en este tramo.</summary>
    public bool IsCurrent { get => _isCurrent; set => Set(ref _isCurrent, value); }

    /// <summary>Pone los valores de un tramo ya normalizado sin avisar de cambios (lo llama el editor al reordenar).</summary>
    public void Load(TemperatureBand band)
    {
        _upToText = band.UpTo is { } t ? t.ToString("0", CultureInfo.InvariantCulture) : "";
        _colorHex = band.Color;
        OnPropertyChanged(nameof(UpToText));
        OnPropertyChanged(nameof(ColorHex));
        OnPropertyChanged(nameof(Brush));
    }

    public RelayCommand RemoveCommand { get; }
    public RelayCommand TogglePickerCommand { get; }
    public IReadOnlyList<SwatchItem> Swatches { get; }

    /// <summary>Panel flotante con la rueda de color de este tramo.</summary>
    public bool IsPickerOpen
    {
        get => _isPickerOpen;
        set
        {
            if (Set(ref _isPickerOpen, value) && !value)
                _pickerClosedAt = DateTime.UtcNow;
        }
    }

    /// <summary>Límite superior en °C (sin incluir). Vacío en el último tramo.</summary>
    public string UpToText
    {
        get => _upToText;
        set
        {
            if (Set(ref _upToText, value))
                _owner.BandsEdited();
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
                _owner.BandsEdited(limitsChanged: false);
        }
    }

    public Brush Brush => LightingEffectEditor.ToBrush(_colorHex);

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

/// <summary>
/// Editor de un efecto de luz (modo, color, brillo, velocidad, fuente y tramos). Lo usan el ajuste general y el
/// panel de cada dispositivo. Avisa de cada cambio con <c>changed(immediate)</c>; quien lo usa decide cómo guardar.
/// </summary>
public sealed class LightingEffectEditor : ObservableObject
{
    /// <summary>Colores rápidos para el modo Estático y Respiración.</summary>
    public static readonly string[] Presets =
    [
        "#FFFFFF", "#EF4444", "#F97316", "#FACC15", "#22C55E", "#14B8A6",
        "#06B6D4", "#3B82F6", "#6366F1", "#8B5CF6", "#D946EF", "#EC4899",
    ];

    /// <summary>Colores rápidos de los tramos.</summary>
    public static readonly string[] BandPresets = ["#3B82F6", "#22C55E", "#FACC15", "#F97316", "#EF4444", "#8B5CF6"];

    private readonly Action<bool> _changed;
    private readonly bool _forDevice;
    private readonly ModeItem[] _allModeItems;
    private IReadOnlyList<string> _hardwareModes = [];
    private IReadOnlyList<ModeItem> _modeItems = [];
    private LightingEffect _effect = new();
    private bool _updating;
    private string _colorHex = "#8B5CF6";
    private double _hue;
    private double _temperature = double.NaN;
    private IReadOnlyList<TemperatureBand> _bandsView = [];
    private string _bandsKey = "";

    /// <param name="forDevice">Editor del panel de un dispositivo: además ofrece los efectos propios de ese dispositivo.</param>
    public LightingEffectEditor(Action<bool> changed, bool forDevice = false)
    {
        _changed = changed;
        _forDevice = forDevice;
        ModeOptions = (forDevice ? Enum.GetValues<LightingMode>() : LightingEffects.GeneralModes)
            .Select(m => new ChoiceOption<LightingMode>(LightingEffects.ModeName(m), m, OnModeChosen))
            .ToArray();
        _allModeItems = ModeOptions.Select(o => new ModeItem(o, o.Value switch
        {
            LightingMode.Off => "Todo apagado",
            LightingMode.Static => "Un color fijo",
            LightingMode.Breathing => "Sube y baja",
            LightingMode.Rainbow => "Todos los colores",
            LightingMode.Hardware => "Efectos del dispositivo",
            LightingMode.PerLed => "Cada LED a mano",
            _ => "Según el calor",
        }, Sample(o.Value))).ToArray();
        _modeItems = VisibleModeItems();
        SourceOptions = Enum.GetValues<LightingSource>()
            .Select(s => new ChoiceOption<LightingSource>(LightingEffects.SourceName(s), s, OnSourceChosen))
            .ToArray();
        Swatches = Presets.Select(hex => new SwatchItem(hex, ToBrush(hex), new RelayCommand(_ => ColorHex = hex))).ToArray();

        AddBandCommand = new RelayCommand(_ => AddBand(), _ => Bands.Count < LightingSettings.MaxBands);
        ResetBandsCommand = new RelayCommand(_ =>
        {
            _effect.Bands = LightingSettings.DefaultBands();
            RebuildBands(force: true);
            Edited();
        });
        Load(_effect);
    }

    /// <summary>Copia del efecto tal como está en el editor.</summary>
    public LightingEffect Effect => _effect.Clone();

    public IReadOnlyList<ChoiceOption<LightingMode>> ModeOptions { get; }

    /// <summary>Fichas de los modos. «Del dispositivo» solo sale si el dispositivo tiene efectos propios.</summary>
    public IReadOnlyList<ModeItem> ModeItems { get => _modeItems; private set => Set(ref _modeItems, value); }

    /// <summary>Efectos propios del dispositivo que se están editando (vacío en el ajuste general).</summary>
    public IReadOnlyList<string> HardwareModes { get => _hardwareModes; private set => Set(ref _hardwareModes, value); }
    public IReadOnlyList<ChoiceOption<LightingSource>> SourceOptions { get; }
    public IReadOnlyList<SwatchItem> Swatches { get; }

    public LightingMode Mode => _effect.Mode;
    public bool ShowColor => Mode is LightingMode.Static or LightingMode.Breathing or LightingMode.Hardware;
    public bool ShowSpeed => Mode is LightingMode.Breathing or LightingMode.Rainbow or LightingMode.Hardware;
    public bool ShowHardware => Mode == LightingMode.Hardware;
    public bool ShowTemperature => Mode == LightingMode.Temperature;
    public bool ShowBrightness => Mode != LightingMode.Off;

    public string ModeHint => Mode switch
    {
        LightingMode.Off => "Luces apagadas.",
        LightingMode.Static => "Un color fijo.",
        LightingMode.Breathing => "El color sube y baja de brillo, sin llegar a apagarse.",
        LightingMode.Rainbow => "Recorre todos los colores.",
        LightingMode.Hardware => "Lo hace el propio dispositivo, sin gastar procesador. No todos los efectos usan el color o la velocidad.",
        LightingMode.PerLed => "Cada LED lleva el color que le pintes abajo, en «Color de cada LED». Los que no pintes quedan apagados.",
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
            _effect.Color = color.ToHex();
            _hue = color.ToHsv().Hue;
            OnPropertyChanged(nameof(Hue));
            OnPropertyChanged(nameof(ColorBrush));
            Edited();
        }
    }

    public Brush ColorBrush => ToBrush(_effect.Color);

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
            _effect.Color = RgbColor.FromHsv(value, 1, 1).ToHex();
            _colorHex = _effect.Color;
            OnPropertyChanged(nameof(ColorHex));
            OnPropertyChanged(nameof(ColorBrush));
            Edited();
        }
    }

    public int Brightness
    {
        get => _effect.Brightness;
        set
        {
            if (_effect.Brightness == value)
                return;
            _effect.Brightness = Math.Clamp(value, 0, 100);
            OnPropertyChanged();
            OnPropertyChanged(nameof(BrightnessText));
            Edited();
        }
    }

    public string BrightnessText => $"{_effect.Brightness} %";

    /// <summary>Efecto elegido del dispositivo (el modo Del dispositivo).</summary>
    public string? HardwareMode
    {
        get => _effect.HardwareMode;
        set
        {
            // Al cambiar la lista, el desplegable manda un null que no es una elección del usuario.
            if (value is null || value == _effect.HardwareMode)
                return;
            _effect.HardwareMode = value;
            OnPropertyChanged();
            Edited(immediate: true);
        }
    }

    public int Speed
    {
        get => _effect.Speed;
        set
        {
            if (_effect.Speed == value)
                return;
            _effect.Speed = Math.Clamp(value, 1, 10);
            OnPropertyChanged();
            Edited();
        }
    }

    public bool SmoothBands
    {
        get => _effect.SmoothBands;
        set
        {
            if (_effect.SmoothBands == value)
                return;
            _effect.SmoothBands = value;
            OnPropertyChanged();
            Edited();
        }
    }

    public ObservableCollection<BandRowViewModel> Bands { get; } = [];

    /// <summary>Los tramos tal como se aplican, para la barra.</summary>
    public IReadOnlyList<TemperatureBand> BandsView { get => _bandsView; private set => Set(ref _bandsView, value); }

    /// <summary>Temperatura que sigue este efecto (NaN sin lectura), para la marca de la barra.</summary>
    public double Temperature
    {
        get => _temperature;
        set
        {
            if (Set(ref _temperature, value))
                UpdateCurrentBand();
        }
    }

    public RelayCommand AddBandCommand { get; }
    public RelayCommand ResetBandsCommand { get; }

    /// <summary>Carga un efecto sin avisar de cambios.</summary>
    public void Load(LightingEffect effect)
    {
        _updating = true;
        _effect = effect.Clone();
        foreach (var o in ModeOptions)
            o.IsChecked = o.Value == _effect.Mode;
        foreach (var o in SourceOptions)
            o.IsChecked = o.Value == _effect.Source;
        if (!string.Equals(_colorHex, _effect.Color, StringComparison.OrdinalIgnoreCase))
        {
            _colorHex = _effect.Color;
            _hue = RgbColor.Parse(_effect.Color, RgbColor.Black).ToHsv().Hue;
        }
        RebuildBands(force: false);
        _updating = false;
        foreach (var name in new[]
                 {
                     nameof(Mode), nameof(ShowColor), nameof(ShowSpeed), nameof(ShowTemperature), nameof(ShowBrightness),
                     nameof(ShowHardware), nameof(HardwareMode),
                     nameof(ModeHint), nameof(ColorHex), nameof(Hue), nameof(ColorBrush), nameof(Brightness),
                     nameof(BrightnessText), nameof(Speed), nameof(SmoothBands),
                 })
            OnPropertyChanged(name);
    }

    /// <summary>Los efectos propios del dispositivo que se está editando. Sin ninguno, la ficha «Del dispositivo» se oculta.</summary>
    public void SetHardwareModes(IReadOnlyList<string> names)
    {
        if (_hardwareModes.SequenceEqual(names))
            return;
        HardwareModes = names;
        ModeItems = VisibleModeItems();
        OnPropertyChanged(nameof(HardwareMode)); // el desplegable vuelve a leer su elección
    }

    private IReadOnlyList<ModeItem> VisibleModeItems() =>
        _allModeItems
            .Where(i => i.Option.Value != LightingMode.Hardware || (_forDevice && _hardwareModes.Count > 0 && !_zoneOnly))
            .Where(i => !_zoneOnly || LightingZones.IsZoneMode(i.Option.Value))
            .Where(i => i.Option.Value != LightingMode.PerLed || (_forDevice && _ledCount >= 2))
            .ToArray();

    private int _ledCount;

    /// <summary>I6: LED del dispositivo. «Por LED» solo sale con dos o más.</summary>
    public void SetLedCount(int count)
    {
        if (_ledCount == count)
            return;
        _ledCount = count;
        ModeItems = VisibleModeItems();
    }

    private bool _zoneOnly;

    /// <summary>I5: editando una zona. Arcoíris y los efectos del dispositivo no se ofrecen (van por todo el dispositivo).</summary>
    public bool ZoneOnly
    {
        get => _zoneOnly;
        set
        {
            if (Set(ref _zoneOnly, value))
                ModeItems = VisibleModeItems();
        }
    }

    /// <summary>Cambia el modo desde fuera (como si se pulsara su ficha).</summary>
    public void SetMode(LightingMode mode)
    {
        if (ModeOptions.FirstOrDefault(o => o.Value == mode) is { } option)
            option.IsChecked = true;
    }

    private void RebuildBands(bool force)
    {
        string key = string.Join('|', _effect.Bands.Select(b => $"{b.UpTo}:{b.Color}"));
        BandsView = _effect.Bands.Select(b => new TemperatureBand { UpTo = b.UpTo, Color = b.Color }).ToArray();
        if (!force && key == _bandsKey)
        {
            UpdateCurrentBand();
            return;
        }
        _bandsKey = key;
        Bands.Clear();
        float? previous = null;
        for (int i = 0; i < _effect.Bands.Count; i++)
        {
            var band = _effect.Bands[i];
            Bands.Add(new BandRowViewModel(this, band, i == _effect.Bands.Count - 1, FromLabel(previous)));
            previous = band.UpTo;
        }
        UpdateCurrentBand();
    }

    private static string FromLabel(float? previous) => previous is { } p ? $"{p:0} °C" : "—";

    /// <summary>Recalcula dónde empieza cada tramo con los límites que hay escritos ahora.</summary>
    private void RefreshRanges()
    {
        float? previous = null;
        foreach (var row in Bands)
        {
            row.FromText = FromLabel(previous);
            if (!row.IsLast && float.TryParse(row.UpToText.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float limit))
                previous = limit;
        }
    }

    /// <summary>Marca el tramo en el que está la temperatura de ahora.</summary>
    private void UpdateCurrentBand()
    {
        int current = double.IsNaN(_temperature) ? -1 : LightingEffects.BandIndex(_effect.Bands, (float)_temperature);
        for (int i = 0; i < Bands.Count; i++)
            Bands[i].IsCurrent = i == current;
    }

    /// <summary>
    /// Tras escribir un límite, los tramos se reordenan y se corrigen (rango, repetidos): las filas se ponen como
    /// quedó el efecto. Se hace después de terminar el cambio para no pisar el cuadro que se está editando.
    /// </summary>
    private void SyncRowsLater()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            SyncRows();
            return;
        }
        dispatcher.BeginInvoke(new Action(SyncRows));
    }

    private void SyncRows()
    {
        if (Bands.Count != _effect.Bands.Count)
        {
            RebuildBands(force: true);
            return;
        }
        _updating = true;
        for (int i = 0; i < Bands.Count; i++)
            Bands[i].Load(_effect.Bands[i]);
        _updating = false;
        RefreshRanges();
        UpdateCurrentBand();
    }

    private void OnModeChosen(ChoiceOption<LightingMode> chosen)
    {
        foreach (var o in ModeOptions)
            if (o != chosen)
                o.IsChecked = false;
        if (_updating || _effect.Mode == chosen.Value)
            return;
        _effect.Mode = chosen.Value;
        // Al elegir «Del dispositivo» por primera vez se parte de su primer efecto.
        if (chosen.Value == LightingMode.Hardware && !_hardwareModes.Contains(_effect.HardwareMode ?? "") && _hardwareModes.Count > 0)
            _effect.HardwareMode = _hardwareModes[0];
        foreach (var name in new[] { nameof(Mode), nameof(ShowColor), nameof(ShowSpeed), nameof(ShowTemperature), nameof(ShowBrightness),
                                     nameof(ShowHardware), nameof(HardwareMode), nameof(ModeHint) })
            OnPropertyChanged(name);
        Edited(immediate: true);
    }

    private void OnSourceChosen(ChoiceOption<LightingSource> chosen)
    {
        foreach (var o in SourceOptions)
            if (o != chosen)
                o.IsChecked = false;
        if (_updating || _effect.Source == chosen.Value)
            return;
        _effect.Source = chosen.Value;
        Edited();
    }

    /// <summary>Un tramo cambió: se aplica si todos son válidos y las filas se ordenan como quedó el efecto.</summary>
    /// <param name="limitsChanged">Cambió un límite (y no solo un color): puede cambiar el orden y los rangos.</param>
    public void BandsEdited(bool limitsChanged = true)
    {
        if (_updating)
            return;
        if (limitsChanged)
            RefreshRanges();
        var bands = Bands.Select(b => b.ToBand()).ToArray();
        if (bands.Any(b => b is null))
            return;
        _effect.Bands = LightingSettings.NormalizeBands(bands!);
        BandsView = _effect.Bands.Select(b => new TemperatureBand { UpTo = b.UpTo, Color = b.Color }).ToArray();
        _bandsKey = string.Join('|', _effect.Bands.Select(b => $"{b.UpTo}:{b.Color}"));
        UpdateCurrentBand();
        if (limitsChanged)
            SyncRowsLater();
        Edited();
    }

    public void RemoveBand(BandRowViewModel row)
    {
        if (row.IsLast || Bands.Count <= 1)
            return;
        Bands.Remove(row);
        var bands = Bands.Select(b => b.ToBand()).Where(b => b is not null).ToArray();
        _effect.Bands = LightingSettings.NormalizeBands(bands!);
        RebuildBands(force: true);
        Edited();
    }

    private void AddBand()
    {
        // Parte el hueco más ancho de la barra con un color intermedio; si ya hay el máximo, no hace nada.
        if (LightingSettings.AddBand(_effect.Bands) is not { } bands)
            return;
        _effect.Bands = bands;
        RebuildBands(force: true);
        Edited();
    }

    private void Edited(bool immediate = false)
    {
        if (!_updating)
            _changed(immediate);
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
            LightingMode.Hardware => new LinearGradientBrush(new GradientStopCollection
            {
                new(C("#06B6D4"), 0), new(C("#8B5CF6"), 0.5), new(C("#EC4899"), 1),
            }, 0),
            // Por LED: tramos de colores distintos, como LED sueltos
            LightingMode.PerLed => new LinearGradientBrush(new GradientStopCollection
            {
                new(C("#EF4444"), 0), new(C("#EF4444"), 0.25), new(C("#3B82F6"), 0.25), new(C("#3B82F6"), 0.5),
                new(C("#22C55E"), 0.5), new(C("#22C55E"), 0.75), new(C("#FACC15"), 0.75), new(C("#FACC15"), 1),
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
