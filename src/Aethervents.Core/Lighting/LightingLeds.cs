namespace Aethervents.Core.Lighting;

/// <summary>
/// I6: color propio por LED. Un LED con color propio lleva siempre ese color (con el brillo del dispositivo),
/// encima de lo que diga el modo o su zona. Arcoíris, los efectos del dispositivo y «Apagada» van por todo el dispositivo.
/// Lógica pura, sin OpenRGB.
/// </summary>
public static class LightingLeds
{
    public static bool DeviceAllows(LightingMode mode) =>
        LightingZones.DeviceAllowsZones(mode) && mode != LightingMode.Off;

    public static bool HasLeds(LightingEffect effect) => effect.Leds is { Count: > 0 };

    public static bool Applies(LightingEffect effect) => HasLeds(effect) && DeviceAllows(effect.Mode);

    /// <summary>Pone el color propio de cada LED (con el brillo en %) sobre los colores ya calculados.</summary>
    public static void Apply(RgbColor[] colors, IReadOnlyDictionary<int, string>? leds, int brightness)
    {
        if (leds is null)
            return;
        double factor = Math.Clamp(brightness, 0, 100) / 100.0;
        foreach (var (index, hex) in leds)
            if (index >= 0 && index < colors.Length && RgbColor.TryParse(hex) is { } color)
                colors[index] = factor >= 1 ? color : color.Scale(factor);
    }

    /// <summary>Nombre del LED que da OpenRGB, o «LED n» si no tiene.</summary>
    public static string Name(IReadOnlyList<string>? names, int index) =>
        names is not null && index >= 0 && index < names.Count && !string.IsNullOrWhiteSpace(names[index])
            ? names[index].Trim()
            : $"LED {index + 1}";
}
