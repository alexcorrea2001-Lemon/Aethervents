namespace Aethervents.Core.Fans;

/// <summary>Modo general de los ventiladores. Los canales en «Auto» lo siguen.</summary>
public enum FanPreset
{
    /// <summary>La BIOS decide (valor inicial: no se toca nada).</summary>
    Bios,
    Silent,
    Balanced,
    Performance,
    /// <summary>Todo al 100 %.</summary>
    Max,
}

/// <summary>
/// Curvas temperatura → porcentaje de cada modo. La temperatura de referencia es la más alta
/// entre la CPU y la GPU, porque los ventiladores de la caja enfrían las dos.
/// Entre dos puntos se interpola en línea recta; fuera de la curva se usa el extremo.
/// </summary>
public static class FanCurves
{
    private static readonly (float Temp, float Duty)[] Silent = [(40, 30), (60, 40), (70, 55), (80, 80), (90, 100)];
    private static readonly (float Temp, float Duty)[] Balanced = [(35, 35), (55, 50), (70, 70), (80, 90), (85, 100)];
    private static readonly (float Temp, float Duty)[] Performance = [(30, 50), (50, 65), (65, 85), (75, 100)];
    private static readonly (float Temp, float Duty)[] Max = [(0, 100)];

    public static IReadOnlyList<(float Temp, float Duty)> Points(FanPreset preset) => preset switch
    {
        FanPreset.Silent => Silent,
        FanPreset.Balanced => Balanced,
        FanPreset.Performance => Performance,
        FanPreset.Max => Max,
        _ => [],
    };

    /// <summary>Porcentaje para una temperatura, o null si el modo es BIOS o no hay temperatura.</summary>
    public static float? DutyFor(FanPreset preset, float? temperature)
    {
        var points = Points(preset);
        if (points.Count == 0)
            return null;
        if (preset == FanPreset.Max)
            return FanLimits.MaxDuty;
        if (temperature is not { } t || float.IsNaN(t))
            return null;

        if (t <= points[0].Temp)
            return FanLimits.ClampDuty(points[0].Duty);
        for (int i = 1; i < points.Count; i++)
        {
            if (t <= points[i].Temp)
            {
                var (t0, d0) = points[i - 1];
                var (t1, d1) = points[i];
                return FanLimits.ClampDuty(d0 + (d1 - d0) * (t - t0) / (t1 - t0));
            }
        }
        return FanLimits.ClampDuty(points[^1].Duty);
    }

    /// <summary>Temperatura de referencia: la más alta de las disponibles.</summary>
    public static float? SourceTemperature(float? cpu, float? gpu) =>
        (cpu, gpu) switch
        {
            ({ } c, { } g) => Math.Max(c, g),
            ({ } c, null) => c,
            (null, { } g) => g,
            _ => null,
        };

    public static string Name(FanPreset preset) => preset switch
    {
        FanPreset.Silent => "Silencioso",
        FanPreset.Balanced => "Equilibrado",
        FanPreset.Performance => "Rendimiento",
        FanPreset.Max => "Máximo",
        _ => "BIOS",
    };

    public static string Description(FanPreset preset) => preset switch
    {
        FanPreset.Silent => "Lo más bajos posible: 30 % hasta 40 °C y suben poco a poco. Para trabajar o ver vídeos.",
        FanPreset.Balanced => "Equilibrio entre ruido y temperatura: 35 % en reposo y 100 % a 85 °C.",
        FanPreset.Performance => "Más aire desde el principio: 50 % en reposo y 100 % a 75 °C. Para jugar.",
        FanPreset.Max => "Todos al 100 %. Para enfriar rápido; es lo más ruidoso.",
        _ => "La placa decide, como sin Aethervents.",
    };
}
