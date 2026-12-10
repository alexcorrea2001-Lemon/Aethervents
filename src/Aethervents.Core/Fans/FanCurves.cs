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
    /// <summary>Curvas dibujadas por el usuario.</summary>
    Custom,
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
        // Personalizado no tiene puntos fijos: el servicio usa las curvas del usuario.
        _ => [],
    };

    public const int MinPoints = 2;
    public const int MaxPoints = 8;
    public const float MinTemp = 0f;
    public const float MaxTemp = 110f;

    /// <summary>Curva inicial del modo Personalizado: la de Equilibrado.</summary>
    public static FanCurvePoint[] DefaultCustom() => Balanced.Select(p => new FanCurvePoint(p.Temp, p.Duty)).ToArray();

    /// <summary>Puntos de un modo predefinido, para dibujarlos.</summary>
    public static FanCurvePoint[] PresetPoints(FanPreset preset) => preset == FanPreset.Max
        ? [new(20, 100), new(100, 100)]
        : Points(preset).Select(p => new FanCurvePoint(p.Temp, p.Duty)).ToArray();

    /// <summary>
    /// Comprueba una curva del usuario: de 2 a 8 puntos, temperaturas entre 0 y 110 °C en orden creciente
    /// (sin repetir). Los porcentajes se ajustan al rango permitido (30–100 %). Devuelve la curva limpia o null.
    /// </summary>
    public static FanCurvePoint[]? Validate(FanCurvePoint[]? points, out string? error)
    {
        error = null;
        if (points is null || points.Length is < MinPoints or > MaxPoints)
        {
            error = $"La curva debe tener entre {MinPoints} y {MaxPoints} puntos.";
            return null;
        }
        var clean = new FanCurvePoint[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (p is null || float.IsNaN(p.Temp) || p.Temp < MinTemp || p.Temp > MaxTemp)
            {
                error = $"Las temperaturas deben estar entre {MinTemp:0} y {MaxTemp:0} °C.";
                return null;
            }
            float temp = MathF.Round(p.Temp, MidpointRounding.AwayFromZero);
            if (i > 0 && temp <= clean[i - 1].Temp)
            {
                error = "Cada punto debe tener una temperatura mayor que el anterior.";
                return null;
            }
            clean[i] = new FanCurvePoint(temp, FanLimits.ClampDuty(p.Duty));
        }
        return clean;
    }

    /// <summary>Porcentaje para una temperatura según una curva (ya validada), o null si no hay temperatura.</summary>
    public static float? DutyFor(IReadOnlyList<FanCurvePoint> curve, float? temperature) =>
        temperature is not { } t || float.IsNaN(t) || curve.Count == 0
            ? null
            : Interpolate(curve.Select(p => (p.Temp, p.Duty)).ToArray(), t);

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
        return Interpolate(points, t);
    }

    private static float Interpolate(IReadOnlyList<(float Temp, float Duty)> points, float t)
    {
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

    public static float? SourceTemperature(FanTempSource source, float? cpu, float? gpu) => source switch
    {
        FanTempSource.Cpu => cpu,
        FanTempSource.Gpu => gpu,
        _ => SourceTemperature(cpu, gpu),
    };

    public static string SourceName(FanTempSource source) => source switch
    {
        FanTempSource.Cpu => "CPU",
        FanTempSource.Gpu => "GPU",
        _ => "La más alta",
    };

    public static string Name(FanPreset preset) => preset switch
    {
        FanPreset.Silent => "Silencioso",
        FanPreset.Balanced => "Equilibrado",
        FanPreset.Performance => "Rendimiento",
        FanPreset.Max => "Máximo",
        FanPreset.Custom => "Personalizado",
        _ => "BIOS",
    };

    public static string Description(FanPreset preset) => preset switch
    {
        FanPreset.Silent => "Lo más bajos posible: 30 % hasta 40 °C y suben poco a poco. Para trabajar o ver vídeos.",
        FanPreset.Balanced => "Equilibrio entre ruido y temperatura: 35 % en reposo y 100 % a 85 °C.",
        FanPreset.Performance => "Más aire desde el principio: 50 % en reposo y 100 % a 75 °C. Para jugar.",
        FanPreset.Max => "Todos al 100 %. Para enfriar rápido; es lo más ruidoso.",
        FanPreset.Custom => "Tus propias curvas: arrastra los puntos para elegir la velocidad a cada temperatura.",
        _ => "La placa decide, como sin Aethervents.",
    };
}
