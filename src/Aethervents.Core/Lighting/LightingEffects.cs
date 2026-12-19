namespace Aethervents.Core.Lighting;

/// <summary>
/// Color de las luces en cada instante según los ajustes. Lógica pura: el servicio solo la llama y
/// envía el resultado a OpenRGB.
/// </summary>
public static class LightingEffects
{
    /// <summary>Modos del ajuste general, del Inicio y de la bandeja. «Hardware» solo se elige por dispositivo.</summary>
    public static readonly LightingMode[] GeneralModes =
        [LightingMode.Off, LightingMode.Static, LightingMode.Breathing, LightingMode.Rainbow, LightingMode.Temperature];

    /// <summary>Si el modo cambia con el tiempo (y hay que enviar colores a menudo).</summary>
    public static bool IsAnimated(LightingMode mode) => mode is LightingMode.Breathing or LightingMode.Rainbow;

    /// <summary>Duración de una vuelta del efecto, en segundos, según la velocidad (1–10).</summary>
    public static double PeriodSeconds(LightingMode mode, int speed)
    {
        speed = Math.Clamp(speed, 1, 10);
        return mode switch
        {
            LightingMode.Breathing => 9.0 - (speed - 1) * 0.8,   // 9 s … 1,8 s
            LightingMode.Rainbow => 30.0 - (speed - 1) * 3.0,    // 30 s … 3 s
            _ => 1,
        };
    }

    /// <summary>
    /// Color en el segundo <paramref name="seconds"/> del efecto, ya con el brillo general aplicado.
    /// <paramref name="temperature"/> solo cuenta en el modo Temperatura; sin lectura se usa el primer tramo.
    /// </summary>
    public static RgbColor ColorAt(LightingSettings settings, double seconds, float? temperature) =>
        ColorAt(settings.General, seconds, temperature);

    /// <summary>Color en el segundo <paramref name="seconds"/> de un efecto, ya con su brillo aplicado.</summary>
    public static RgbColor ColorAt(LightingEffect settings, double seconds, float? temperature)
    {
        var color = settings.Mode switch
        {
            LightingMode.Off => RgbColor.Black,
            // Hardware sin un modo que el dispositivo conozca se queda en el color fijo.
            LightingMode.Static or LightingMode.Hardware => RgbColor.Parse(settings.Color, RgbColor.Black),
            LightingMode.Breathing => Breathe(RgbColor.Parse(settings.Color, RgbColor.Black), seconds, settings.Speed),
            LightingMode.Rainbow => RgbColor.FromHsv(seconds / PeriodSeconds(LightingMode.Rainbow, settings.Speed) * 360, 1, 1),
            LightingMode.Temperature => ForTemperature(settings.Bands, temperature, settings.SmoothBands),
            // Por LED: el color «del dispositivo» (lista, vista previa) es el del primer LED pintado.
            LightingMode.PerLed => settings.Leds?.OrderBy(p => p.Key).Select(p => RgbColor.TryParse(p.Value)).FirstOrDefault(c => c is not null)
                                   ?? RgbColor.Black,
            _ => RgbColor.Black,
        };
        return color.Scale(settings.Brightness / 100.0);
    }

    private static RgbColor Breathe(RgbColor color, double seconds, int speed)
    {
        double period = PeriodSeconds(LightingMode.Breathing, speed);
        double phase = seconds % period / period;
        // Entre el 5 % y el 100 %: nunca se apaga del todo.
        double level = 0.05 + 0.95 * (0.5 - 0.5 * Math.Cos(phase * 2 * Math.PI));
        return color.Scale(level);
    }

    /// <summary>Ancho de la mezcla entre dos tramos con el paso suave, en °C a cada lado del límite.</summary>
    public const float BlendHalfWidth = 3f;

    /// <summary>
    /// Color del tramo de la temperatura. Con <paramref name="smooth"/>, cerca de un límite (±3 °C) se mezcla
    /// con el tramo vecino, para que el color no salte de golpe.
    /// </summary>
    public static RgbColor ForTemperature(IReadOnlyList<TemperatureBand> bands, float? temperature, bool smooth)
    {
        if (bands.Count == 0)
            return RgbColor.Black;
        var colors = bands.Select(b => RgbColor.Parse(b.Color, RgbColor.Black)).ToArray();
        if (temperature is not { } t || float.IsNaN(t))
            return colors[0];

        int index = BandIndex(bands, t);
        if (!smooth)
            return colors[index];

        // Límite de abajo (con el tramo anterior) y de arriba (con el siguiente). La mezcla nunca pasa de la mitad
        // de un tramo, para que dos tramos estrechos no se pisen y el color no salte.
        if (index > 0 && bands[index - 1].UpTo is { } low)
        {
            float half = BlendHalfWidthAt(bands, index - 1);
            if (half > 0 && t < low + half)
                return colors[index - 1].Lerp(colors[index], (t - (low - half)) / (2 * half));
        }
        if (index + 1 < bands.Count && bands[index].UpTo is { } high)
        {
            float half = BlendHalfWidthAt(bands, index);
            if (half > 0 && t >= high - half)
                return colors[index].Lerp(colors[index + 1], (t - (high - half)) / (2 * half));
        }
        return colors[index];
    }

    /// <summary>
    /// Mitad del ancho de la mezcla en el límite que cierra el tramo <paramref name="index"/>: <see cref="BlendHalfWidth"/>,
    /// o menos si uno de los dos tramos que separa es más estrecho que el doble.
    /// </summary>
    public static float BlendHalfWidthAt(IReadOnlyList<TemperatureBand> bands, int index)
    {
        if (index < 0 || index >= bands.Count || bands[index].UpTo is not { } limit)
            return 0;
        float lower = index == 0 ? LightingSettings.MinBandTemp : bands[index - 1].UpTo ?? LightingSettings.MinBandTemp;
        float upper = index + 1 < bands.Count && bands[index + 1].UpTo is { } next ? next : float.PositiveInfinity;
        return Math.Max(0, Math.Min(BlendHalfWidth, Math.Min((limit - lower) / 2, (upper - limit) / 2)));
    }

    /// <summary>Tramo de una temperatura: el primero cuyo límite es mayor que ella; si no, el último.</summary>
    public static int BandIndex(IReadOnlyList<TemperatureBand> bands, float temperature)
    {
        for (int i = 0; i < bands.Count; i++)
            if (bands[i].UpTo is not { } upTo || temperature < upTo)
                return i;
        return bands.Count - 1;
    }

    /// <summary>Temperatura que sigue el modo Temperatura.</summary>
    public static float? Temperature(LightingSource source, float? cpu, float? gpu) => source switch
    {
        LightingSource.Cpu => cpu,
        LightingSource.Gpu => gpu,
        _ => cpu is null ? gpu : gpu is null ? cpu : Math.Max(cpu.Value, gpu.Value),
    };

    public static string ModeName(LightingMode mode) => mode switch
    {
        LightingMode.Off => "Apagada",
        LightingMode.Static => "Estático",
        LightingMode.Breathing => "Respiración",
        LightingMode.Rainbow => "Arcoíris",
        LightingMode.Temperature => "Temperatura",
        LightingMode.Hardware => "Del dispositivo",
        LightingMode.PerLed => "Por LED",
        _ => mode.ToString(),
    };

    public static string SourceName(LightingSource source) => source switch
    {
        LightingSource.Cpu => "Procesador",
        LightingSource.Gpu => "Tarjeta gráfica",
        _ => "La más alta",
    };
}
