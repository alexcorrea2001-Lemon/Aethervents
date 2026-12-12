namespace Aethervents.Core.Lighting;

/// <summary>Un modo del dispositivo ya preparado para enviar, y el color de los LED si el modo lo pide aparte.</summary>
/// <param name="Mode">Modo con velocidad, brillo y colores puestos.</param>
/// <param name="LedColor">Color que hay que mandar a todos los LED después de cambiar de modo (modos «por LED»), o null.</param>
public sealed record HardwareSetting(OpenRgbMode Mode, RgbColor? LedColor)
{
    /// <summary>Resumen de lo que se envía: si no cambia, no hace falta volver a enviarlo.</summary>
    public string Key =>
        $"{Mode.Name}|{Mode.Speed}|{Mode.Brightness}|{Mode.ColorMode}|{string.Join(',', (Mode.Colors ?? []).Select(c => c.ToHex()))}|{LedColor?.ToHex()}";
}

/// <summary>
/// Efectos propios del hardware: usa los modos que el dispositivo trae de fábrica (a través de OpenRGB) en lugar de
/// calcular el color desde Aethervents. No gasta CPU. Lógica pura, sin red.
/// </summary>
public static class HardwareEffects
{
    /// <summary>El modo de colores directos, que Aethervents ya usa para sus propios efectos: no se ofrece.</summary>
    private static bool IsDirect(OpenRgbMode mode) => mode.Name.Equals("Direct", StringComparison.OrdinalIgnoreCase);

    /// <summary>Efectos que se pueden elegir en un dispositivo: todos sus modos menos «Direct».</summary>
    public static string[] ModeNames(OpenRgbDevice device) =>
        device.Modes.Where(m => !IsDirect(m)).Select(m => m.Name).ToArray();

    /// <summary>El modo con ese nombre (sin distinguir mayúsculas) y su posición en la lista del dispositivo.</summary>
    public static (int Index, OpenRgbMode Mode)? Find(OpenRgbDevice device, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        for (int i = 0; i < device.Modes.Length; i++)
            if (!IsDirect(device.Modes[i]) && device.Modes[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return (i, device.Modes[i]);
        return null;
    }

    /// <summary>
    /// Pone velocidad, brillo y color del efecto en el modo del dispositivo, dentro de los límites que él declara.
    /// La velocidad 1–10 se reparte entre su mínimo y su máximo (valen los rangos invertidos). Sin brillo propio,
    /// el brillo se aplica al color.
    /// </summary>
    public static HardwareSetting Configure(OpenRgbMode mode, LightingEffect effect)
    {
        double brightness = Math.Clamp(effect.Brightness, 0, 100) / 100.0;
        var color = RgbColor.Parse(effect.Color, RgbColor.Black);

        uint speed = mode.Speed;
        if (mode.HasSpeed)
            speed = Lerp(mode.SpeedMin, mode.SpeedMax, (Math.Clamp(effect.Speed, 1, 10) - 1) / 9.0);

        uint level = mode.Brightness;
        if (mode.HasBrightness)
            level = Lerp(mode.BrightnessMin, mode.BrightnessMax, brightness);
        else
            color = color.Scale(brightness);

        uint colorMode;
        RgbColor[] colors;
        RgbColor? ledColor = null;
        if (mode.HasModeSpecificColor && mode.ColorsMax > 0)
        {
            colorMode = OpenRgbMode.ColorModeModeSpecific;
            int count = (int)Math.Clamp(Math.Max(mode.ColorsMin, 1u), 1u, mode.ColorsMax);
            colors = Enumerable.Repeat(color, count).ToArray();
        }
        else if (mode.HasPerLedColor)
        {
            // El color de cada LED se manda aparte, después de cambiar de modo.
            colorMode = OpenRgbMode.ColorModePerLed;
            colors = [];
            ledColor = color;
        }
        else if (mode.HasRandomColor)
        {
            colorMode = OpenRgbMode.ColorModeRandom;
            colors = [];
        }
        else
        {
            colorMode = 0;
            colors = [];
        }

        return new HardwareSetting(
            mode with { Speed = speed, Brightness = level, ColorMode = colorMode, Colors = colors },
            ledColor);
    }

    private static uint Lerp(uint from, uint to, double t) =>
        (uint)Math.Round(from + ((double)to - from) * Math.Clamp(t, 0, 1), MidpointRounding.AwayFromZero);
}
