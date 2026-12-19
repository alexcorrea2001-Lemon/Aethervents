namespace Aethervents.Core.Lighting;

/// <summary>
/// I6: el modo «Por LED». Cada LED lleva el color que se le pinta (con el brillo del dispositivo); los que no, apagados.
/// Con cualquier otro modo los colores guardados no se usan. Lógica pura, sin OpenRGB.
/// </summary>
public static class LightingLeds
{
    public static bool Applies(LightingEffect effect) => effect.Mode == LightingMode.PerLed;

    /// <summary>Color de cada LED del dispositivo en el modo «Por LED».</summary>
    public static RgbColor[] Compose(int ledCount, IReadOnlyDictionary<int, string>? leds, int brightness)
    {
        var colors = new RgbColor[Math.Max(0, ledCount)];
        Array.Fill(colors, RgbColor.Black);
        if (leds is null)
            return colors;
        double factor = Math.Clamp(brightness, 0, 100) / 100.0;
        foreach (var (index, hex) in leds)
            if (index >= 0 && index < colors.Length && RgbColor.TryParse(hex) is { } color)
                colors[index] = factor >= 1 ? color : color.Scale(factor);
        return colors;
    }

    /// <summary>Nombre del LED que da OpenRGB, o «LED n» si no tiene.</summary>
    public static string Name(IReadOnlyList<string>? names, int index) =>
        names is not null && index >= 0 && index < names.Count && !string.IsNullOrWhiteSpace(names[index])
            ? names[index].Trim()
            : $"LED {index + 1}";
}
