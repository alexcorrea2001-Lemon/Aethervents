namespace Aethervents.Core.Lighting;

/// <summary>Qué hacen las luces.</summary>
public enum LightingMode
{
    /// <summary>Todo apagado (negro).</summary>
    Off,
    /// <summary>Un color fijo.</summary>
    Static,
    /// <summary>El color sube y baja de brillo.</summary>
    Breathing,
    /// <summary>Recorre todos los colores.</summary>
    Rainbow,
    /// <summary>El color sigue la temperatura de un sensor, por tramos.</summary>
    Temperature,
}

/// <summary>Qué temperatura sigue el modo Temperatura.</summary>
public enum LightingSource
{
    /// <summary>La más alta entre CPU y GPU.</summary>
    Max,
    Cpu,
    Gpu,
}

/// <summary>Un tramo del modo Temperatura: hasta <see cref="UpTo"/> °C (sin incluir), este color. El último no tiene límite.</summary>
public sealed class TemperatureBand
{
    public float? UpTo { get; set; }
    public string Color { get; set; } = "#22C55E";
}

/// <summary>Un efecto de luz: qué hace, con qué color, brillo y velocidad.</summary>
public sealed class LightingEffect
{
    public LightingMode Mode { get; set; } = LightingMode.Temperature;

    /// <summary>Color de los modos Estático y Respiración.</summary>
    public string Color { get; set; } = "#8B5CF6";

    /// <summary>Brillo, 0–100.</summary>
    public int Brightness { get; set; } = 100;

    /// <summary>Velocidad de los efectos, 1 (lento) a 10 (rápido).</summary>
    public int Speed { get; set; } = 5;

    public LightingSource Source { get; set; } = LightingSource.Max;

    /// <summary>Tramos del modo Temperatura, de menor a mayor.</summary>
    public List<TemperatureBand> Bands { get; set; } = LightingSettings.DefaultBands();

    /// <summary>Paso suave entre los colores de dos tramos (en lugar de un salto).</summary>
    public bool SmoothBands { get; set; } = true;

    /// <summary>Corrige valores fuera de rango y deja los tramos ordenados, con el último sin límite.</summary>
    public void Normalize()
    {
        if (!Enum.IsDefined(Mode))
            Mode = LightingMode.Temperature;
        if (!Enum.IsDefined(Source))
            Source = LightingSource.Max;
        Color = RgbColor.Parse(Color, new RgbColor(0x8B, 0x5C, 0xF6)).ToHex();
        Brightness = Math.Clamp(Brightness, 0, 100);
        Speed = Math.Clamp(Speed, 1, 10);
        Bands = LightingSettings.NormalizeBands(Bands);
    }

    public LightingEffect Clone() => new()
    {
        Mode = Mode,
        Color = Color,
        Brightness = Brightness,
        Speed = Speed,
        Source = Source,
        Bands = CloneBands(Bands),
        SmoothBands = SmoothBands,
    };

    internal static List<TemperatureBand> CloneBands(IEnumerable<TemperatureBand>? bands) =>
        (bands ?? []).Select(b => new TemperatureBand { UpTo = b.UpTo, Color = b.Color }).ToList();
}

/// <summary>
/// Ajustes de la iluminación, guardados por el servicio en lighting.json. Los campos del efecto en la raíz
/// son el ajuste general; <see cref="Custom"/> guarda los dispositivos con ajuste propio.
/// </summary>
public sealed class LightingSettings
{
    public const int MaxBands = 6;
    public const float MinBandTemp = 20;
    public const float MaxBandTemp = 110;

    /// <summary>Si Aethervents controla las luces. Apagado no toca nada (las luces se quedan como estén).</summary>
    public bool Enabled { get; set; }

    public LightingMode Mode { get; set; } = LightingMode.Temperature;

    /// <summary>Color de los modos Estático y Respiración.</summary>
    public string Color { get; set; } = "#8B5CF6";

    /// <summary>Brillo general, 0–100.</summary>
    public int Brightness { get; set; } = 100;

    /// <summary>Velocidad de los efectos, 1 (lento) a 10 (rápido).</summary>
    public int Speed { get; set; } = 5;

    public LightingSource Source { get; set; } = LightingSource.Max;

    /// <summary>Tramos del modo Temperatura, de menor a mayor.</summary>
    public List<TemperatureBand> Bands { get; set; } = DefaultBands();

    /// <summary>Paso suave entre los colores de dos tramos (en lugar de un salto).</summary>
    public bool SmoothBands { get; set; } = true;

    /// <summary>Dispositivos con ajuste propio, por su clave. Se conservan aunque el dispositivo no esté conectado.</summary>
    public Dictionary<string, LightingEffect> Custom { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Dispositivos que Aethervents no toca (por su clave).</summary>
    public List<string> DisabledDevices { get; set; } = [];

    /// <summary>Dispositivos apagados por defecto (memoria RAM) que el usuario activó, por su clave.</summary>
    public List<string> ExtraDevices { get; set; } = [];

    /// <summary>Puerto del servidor SDK de OpenRGB.</summary>
    public int Port { get; set; } = 6742;

    /// <summary>Copia del ajuste general.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public LightingEffect General => new()
    {
        Mode = Mode,
        Color = Color,
        Brightness = Brightness,
        Speed = Speed,
        Source = Source,
        Bands = LightingEffect.CloneBands(Bands),
        SmoothBands = SmoothBands,
    };

    /// <summary>Cambia el ajuste general. Los dispositivos con ajuste propio no cambian.</summary>
    public void SetGeneral(LightingEffect effect)
    {
        Mode = effect.Mode;
        Color = effect.Color;
        Brightness = effect.Brightness;
        Speed = effect.Speed;
        Source = effect.Source;
        Bands = LightingEffect.CloneBands(effect.Bands);
        SmoothBands = effect.SmoothBands;
    }

    public bool IsCustom(string deviceKey) => Custom.ContainsKey(deviceKey);

    /// <summary>El efecto que sigue un dispositivo: el suyo o el general.</summary>
    public LightingEffect EffectFor(string deviceKey) =>
        Custom.TryGetValue(deviceKey, out var effect) && effect is not null ? effect : General;

    /// <summary>Da ajuste propio al dispositivo, empezando por una copia del general. Si ya lo tiene, no cambia.</summary>
    public void Customize(string deviceKey)
    {
        if (!string.IsNullOrWhiteSpace(deviceKey) && !Custom.ContainsKey(deviceKey))
            Custom[deviceKey] = General;
    }

    /// <summary>El dispositivo vuelve a seguir el ajuste general.</summary>
    public void ResetToGeneral(string deviceKey) => Custom.Remove(deviceKey);

    public static List<TemperatureBand> DefaultBands() =>
    [
        new() { UpTo = 60, Color = "#22C55E" },
        new() { UpTo = 80, Color = "#FACC15" },
        new() { UpTo = null, Color = "#EF4444" },
    ];

    /// <summary>Corrige valores fuera de rango, el general y cada ajuste propio.</summary>
    public void Normalize()
    {
        var general = General;
        general.Normalize();
        SetGeneral(general);
        if (Port is < 1 or > 65535)
            Port = 6742;
        DisabledDevices = (DisabledDevices ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).ToList();
        ExtraDevices = (ExtraDevices ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).ToList();

        var custom = new Dictionary<string, LightingEffect>(StringComparer.Ordinal);
        foreach (var (key, effect) in Custom ?? [])
        {
            if (string.IsNullOrWhiteSpace(key) || effect is null)
                continue;
            effect.Normalize();
            custom[key] = effect;
        }
        Custom = custom;
    }

    public static List<TemperatureBand> NormalizeBands(IEnumerable<TemperatureBand>? bands)
    {
        var list = (bands ?? [])
            .Where(b => b is not null)
            .Select(b => new TemperatureBand
            {
                UpTo = b.UpTo is { } t && !float.IsNaN(t) ? MathF.Round(Math.Clamp(t, MinBandTemp, MaxBandTemp)) : null,
                Color = RgbColor.Parse(b.Color, new RgbColor(0x22, 0xC5, 0x5E)).ToHex(),
            })
            .Take(MaxBands)
            .ToList();
        if (list.Count == 0)
            return DefaultBands();

        // Con límite y ordenados; sin repetir el mismo límite. El último tramo nunca tiene límite.
        var limited = list.Where(b => b.UpTo is not null).GroupBy(b => b.UpTo).Select(g => g.First()).OrderBy(b => b.UpTo).ToList();
        var last = list.LastOrDefault(b => b.UpTo is null) ?? limited[^1];
        limited.Remove(last);
        last.UpTo = null;
        limited.Add(last);
        return limited;
    }

    public LightingSettings Clone()
    {
        var copy = new LightingSettings
        {
            Enabled = Enabled,
            Custom = new((Custom ?? []).Where(p => p.Value is not null).Select(p => KeyValuePair.Create(p.Key, p.Value.Clone())),
                StringComparer.Ordinal),
            DisabledDevices = [.. DisabledDevices ?? []],
            ExtraDevices = [.. ExtraDevices ?? []],
            Port = Port,
        };
        copy.SetGeneral(General);
        return copy;
    }
}

/// <summary>Un dispositivo de OpenRGB tal como lo ve la interfaz.</summary>
/// <param name="Key">Clave estable: nombre y ubicación.</param>
/// <param name="Supported">Probado con Aethervents (placa y gráfica). El resto se marca «no probado».</param>
public sealed record LightingDeviceInfo(
    string Key,
    string Name,
    string TypeName,
    int Zones,
    int Leds,
    bool Enabled,
    bool Supported,
    bool Custom = false,
    LightingMode Mode = LightingMode.Static,
    string? CurrentColor = null);

/// <summary>Estado de la iluminación.</summary>
/// <param name="Connected">Conectado al servidor SDK de OpenRGB.</param>
/// <param name="Note">Por qué no hay conexión, o un aviso.</param>
/// <param name="CurrentColor">Color que se está enviando ahora (para la vista previa), o null.</param>
/// <param name="Temperature">Temperatura que sigue el modo Temperatura, si hay.</param>
public sealed record LightingStatus(
    bool Connected,
    string? Note,
    LightingDeviceInfo[] Devices,
    LightingSettings Settings,
    string? CurrentColor = null,
    float? Temperature = null,
    string? ServerName = null,
    float? CpuTemperature = null,
    float? GpuTemperature = null);

/// <summary>Nuevos ajustes de iluminación.</summary>
public sealed record LightingSetRequest(LightingSettings Settings);
