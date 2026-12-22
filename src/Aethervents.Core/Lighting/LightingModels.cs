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
    /// <summary>Un efecto del propio dispositivo (un modo de OpenRGB). Solo se elige por dispositivo.</summary>
    Hardware,
    /// <summary>I6: cada LED con el color que se le pinta; los que no, apagados. Solo se elige por dispositivo.</summary>
    PerLed,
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

    /// <summary>Nombre del modo del dispositivo que usa el modo Hardware (por ejemplo «Rainbow Wave»).</summary>
    public string? HardwareMode { get; set; }

    /// <summary>
    /// I5: zonas con modo propio, por el nombre de la zona en OpenRGB. Null (o vacío): todas igual, como siempre.
    /// Solo se usan si el modo del dispositivo lo permite (<see cref="LightingZones.Applies"/>).
    /// </summary>
    public Dictionary<string, LightingEffect>? Zones { get; set; }

    /// <summary>
    /// I6: LED con color propio, por su número (0 = primero) dentro del dispositivo. Null: ninguno.
    /// Solo se usan si el modo del dispositivo lo permite (<see cref="LightingLeds.Applies"/>).
    /// </summary>
    public Dictionary<int, string>? Leds { get; set; }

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
        HardwareMode = LightingSettings.CleanName(HardwareMode);
        Zones = NormalizeZones(Zones);
        Leds = NormalizeLeds(Leds);
    }

    internal static Dictionary<int, string>? NormalizeLeds(Dictionary<int, string>? leds)
    {
        if (leds is null)
            return null;
        var clean = new Dictionary<int, string>();
        foreach (var (index, hex) in leds)
            if (index >= 0 && RgbColor.TryParse(hex) is { } color)
                clean[index] = color.ToHex();
        return clean.Count == 0 ? null : clean;
    }

    private static Dictionary<string, LightingEffect>? NormalizeZones(Dictionary<string, LightingEffect>? zones)
    {
        if (zones is null)
            return null;
        var clean = new Dictionary<string, LightingEffect>(StringComparer.Ordinal);
        foreach (var (name, zone) in zones)
        {
            if (LightingSettings.CleanName(name) is not { } key || zone is null)
                continue;
            zone.Zones = null;
            zone.Leds = null;
            zone.Normalize();
            zone.HardwareMode = null;
            if (!LightingZones.IsZoneMode(zone.Mode))
                zone.Mode = LightingMode.Static;
            clean[key] = zone;
        }
        return clean.Count == 0 ? null : clean;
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
        HardwareMode = HardwareMode,
        Zones = Zones?.Where(p => p.Value is not null)
            .ToDictionary(p => p.Key, p => p.Value.Clone(), StringComparer.Ordinal),
        Leds = Leds is null ? null : new Dictionary<int, string>(Leds),
    };

    internal static List<TemperatureBand> CloneBands(IEnumerable<TemperatureBand>? bands) =>
        (bands ?? []).Select(b => new TemperatureBand { UpTo = b.UpTo, Color = b.Color }).ToList();
}

/// <summary>
/// Ajustes de la iluminación, guardados por el servicio en lighting.json. Los campos del efecto en la raíz
/// son el ajuste general; <see cref="Custom"/> guarda los dispositivos con ajuste propio.
/// </summary>
public sealed partial class LightingSettings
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

    /// <summary>Modo del dispositivo del ajuste general cuando es Hardware (normalmente solo se usa por dispositivo).</summary>
    public string? HardwareMode { get; set; }

    /// <summary>Dispositivos con ajuste propio, por su clave. Se conservan aunque el dispositivo no esté conectado.</summary>
    public Dictionary<string, LightingEffect> Custom { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Dispositivos que Aethervents no toca (por su clave).</summary>
    public List<string> DisabledDevices { get; set; } = [];

    /// <summary>Dispositivos apagados por defecto (memoria RAM) que el usuario activó, por su clave.</summary>
    public List<string> ExtraDevices { get; set; } = [];

    /// <summary>Puerto del servidor SDK de OpenRGB.</summary>
    public int Port { get; set; } = 6742;

    /// <summary>Perfil de OpenRGB que se carga al dejar de controlar las luces. Null: no se hace nada.</summary>
    public string? RestoreProfile { get; set; }

    /// <summary>Recorta un nombre y lo deja en null si queda vacío o es demasiado largo para ser un nombre real.</summary>
    public static string? CleanName(string? name)
    {
        string? trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > 200 ? null : trimmed;
    }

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
        HardwareMode = HardwareMode,
    };

    /// <summary>Cambia el ajuste general. Los dispositivos con ajuste propio no cambian.</summary>
    public void SetGeneral(LightingEffect effect)
    {
        Mode = effect.Mode == LightingMode.PerLed ? LightingMode.Static : effect.Mode;
        Color = effect.Color;
        Brightness = effect.Brightness;
        Speed = effect.Speed;
        Source = effect.Source;
        Bands = LightingEffect.CloneBands(effect.Bands);
        SmoothBands = effect.SmoothBands;
        HardwareMode = effect.HardwareMode;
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

    /// <summary>
    /// Cambia el modo de todos los dispositivos a la vez (Inicio y bandeja). Cada uno conserva su color, brillo y tramos.
    /// «Del dispositivo» no es un modo común: no se aplica a todos.
    /// </summary>
    public void SetAllMode(LightingMode mode)
    {
        if (mode is LightingMode.Hardware or LightingMode.PerLed)
            return;
        Mode = mode;
        foreach (var effect in Custom.Values)
            if (effect is not null)
                effect.Mode = mode;
    }

    /// <summary>
    /// Copia un ajuste a todos los dispositivos dados. Si el ajuste es «Del dispositivo», lo reciben solo los que tienen
    /// ese efecto; el resto queda en color fijo con el mismo color. El ajuste de fondo (para dispositivos nuevos) nunca es «Del dispositivo».
    /// </summary>
    public void ApplyToAll(LightingEffect effect, IEnumerable<string> deviceKeys, Func<string, bool>? hasHardwareMode = null)
    {
        bool hardware = effect.Mode == LightingMode.Hardware;
        bool perLed = effect.Mode == LightingMode.PerLed; // los LED son de cada dispositivo: los demás quedan en color fijo
        var common = effect.Clone();
        common.Zones = null;
        common.Leds = null;
        if (hardware || perLed)
            common.Mode = LightingMode.Static;
        SetGeneral(common);
        foreach (var key in deviceKeys)
        {
            if (string.IsNullOrWhiteSpace(key))
                continue;
            var copy = effect.Clone();
            copy.Zones = null; // cada dispositivo tiene sus propias zonas
            copy.Leds = null;  // y sus propios LED
            if (perLed || (hardware && hasHardwareMode?.Invoke(key) != true))
                copy.Mode = LightingMode.Static;
            Custom[key] = copy;
        }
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
        RestoreProfile = CleanName(RestoreProfile);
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
        LedProfiles = NormalizeProfiles(LedProfiles);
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

    /// <summary>
    /// Añade un tramo partiendo el hueco más ancho de la barra (a la mitad, con un color intermedio). Devuelve null si ya
    /// hay <see cref="MaxBands"/> o no queda sitio (menos de 4 °C de hueco).
    /// </summary>
    public static List<TemperatureBand>? AddBand(IEnumerable<TemperatureBand>? bands)
    {
        var current = NormalizeBands(bands);
        if (current.Count >= MaxBands)
            return null;

        // Bordes de cada tramo: el mínimo de la barra, cada límite y el máximo.
        var edges = new List<float> { MinBandTemp };
        edges.AddRange(current.Where(b => b.UpTo is not null).Select(b => b.UpTo!.Value));
        edges.Add(MaxBandTemp);

        int best = -1;
        float bestGap = 0;
        for (int i = 0; i + 1 < edges.Count; i++)
        {
            float gap = edges[i + 1] - edges[i];
            if (gap >= bestGap) // a igualdad, el más caliente
            {
                bestGap = gap;
                best = i;
            }
        }
        if (best < 0 || bestGap < 4)
            return null;

        float limit = MathF.Round(edges[best] + bestGap / 2);
        var before = RgbColor.Parse(current[Math.Max(best - 1, 0)].Color, new RgbColor(0x22, 0xC5, 0x5E));
        var after = RgbColor.Parse(current[best].Color, new RgbColor(0x22, 0xC5, 0x5E));
        var list = LightingEffect.CloneBands(current);
        list.Insert(best, new TemperatureBand { UpTo = limit, Color = before.Lerp(after, 0.5).ToHex() });
        return NormalizeBands(list);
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
            RestoreProfile = RestoreProfile,
            LedProfiles = [.. (LedProfiles ?? []).Where(p => p is not null).Select(p => p with { Leds = new(p.Leds ?? []) })],
        };
        copy.SetGeneral(General);
        return copy;
    }
}

/// <summary>Un dispositivo de OpenRGB tal como lo ve la interfaz.</summary>
/// <param name="Key">Clave estable: nombre y ubicación.</param>
/// <param name="HardwareModes">Efectos propios del dispositivo que se pueden elegir (todos sus modos menos «Direct»).</param>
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
    string? CurrentColor = null,
    string[]? HardwareModes = null,
    LightingZoneInfo[]? ZoneList = null,
    string[]? LedNames = null);

/// <summary>Estado de la iluminación.</summary>
/// <param name="Connected">Conectado al servidor SDK de OpenRGB.</param>
/// <param name="Note">Por qué no hay conexión, o un aviso.</param>
/// <param name="CurrentColor">Color que se está enviando ahora (para la vista previa), o null.</param>
/// <param name="Temperature">Temperatura que sigue el modo Temperatura, si hay.</param>
/// <param name="Profiles">Perfiles guardados en OpenRGB (para elegir cuál cargar al dejar de controlar las luces).</param>
public sealed record LightingStatus(
    bool Connected,
    string? Note,
    LightingDeviceInfo[] Devices,
    LightingSettings Settings,
    string? CurrentColor = null,
    float? Temperature = null,
    string? ServerName = null,
    float? CpuTemperature = null,
    float? GpuTemperature = null,
    string[]? Profiles = null);

/// <summary>Nuevos ajustes de iluminación.</summary>
public sealed record LightingSetRequest(LightingSettings Settings);
