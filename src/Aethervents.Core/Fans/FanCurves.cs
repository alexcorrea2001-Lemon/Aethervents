namespace Aethervents.Core.Fans;

/// <summary>Modo general de los ventiladores. Los canales en «Auto» lo siguen.</summary>
/// <summary>Modos fijos del formato anterior. Solo se usa para leer configuraciones antiguas.</summary>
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

    /// <summary>Curvas de serie: no se pueden cambiar ni borrar, pero sí duplicar.</summary>
    public static IReadOnlyList<FanCurveDef> BuiltIns { get; } =
    [
        new("silent", "Silencioso", FanTempSource.Auto, ToPoints(Silent), BuiltIn: true),
        new("balanced", "Equilibrado", FanTempSource.Auto, ToPoints(Balanced), BuiltIn: true),
        new("performance", "Rendimiento", FanTempSource.Auto, ToPoints(Performance), BuiltIn: true),
        new("max", "Máximo", FanTempSource.Auto, [new(20, 100), new(100, 100)], BuiltIn: true),
    ];

    public const int MaxNameLength = 30;

    public static bool IsBuiltIn(string id) => BuiltIns.Any(c => c.Id == id);

    public static FanCurveDef? BuiltInCurve(string id) => BuiltIns.FirstOrDefault(c => c.Id == id);

    public static string? BuiltInId(FanPreset preset) => preset switch
    {
        FanPreset.Silent => "silent",
        FanPreset.Balanced => "balanced",
        FanPreset.Performance => "performance",
        FanPreset.Max => "max",
        _ => null,
    };

    public static string CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > MaxNameLength)
            clean = clean[..MaxNameLength].TrimEnd();
        return clean.Length == 0 ? "Curva" : clean;
    }

    /// <summary>Temperatura que sigue una curva para un ventilador concreto.</summary>
    public static float? Temperature(FanTempSource source, bool isGpuFan, float? cpu, float? gpu) => source switch
    {
        FanTempSource.Cpu => cpu,
        FanTempSource.Gpu => gpu,
        FanTempSource.Max => SourceTemperature(cpu, gpu),
        _ => isGpuFan ? gpu : SourceTemperature(cpu, gpu),
    };

    private static FanCurvePoint[] ToPoints((float Temp, float Duty)[] points) =>
        points.Select(p => new FanCurvePoint(p.Temp, p.Duty)).ToArray();

    /// <summary>Curva inicial de una curva nueva: la de Equilibrado.</summary>
    public static FanCurvePoint[] DefaultCustom() => Balanced.Select(p => new FanCurvePoint(p.Temp, p.Duty)).ToArray();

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

    public static string SourceName(FanTempSource source) => source switch
    {
        FanTempSource.Cpu => "CPU",
        FanTempSource.Gpu => "GPU",
        FanTempSource.Max => "La más alta",
        _ => "Según el ventilador",
    };

    public static string SourceDescription(FanTempSource source) => source switch
    {
        FanTempSource.Cpu => "Reacciona a la temperatura de la CPU.",
        FanTempSource.Gpu => "Reacciona a la temperatura de la GPU.",
        FanTempSource.Max => "Reacciona a la temperatura más alta entre CPU y GPU.",
        _ => "Los ventiladores de la gráfica reaccionan a la GPU; los demás, a la más alta entre CPU y GPU.",
    };

    /// <summary>Explicación de una curva de serie, o null si es del usuario.</summary>
    /// <summary>Texto corto bajo el nombre de una curva en las fichas del modo general.</summary>
    public static string ShortLabel(string? curveId, FanTempSource source = FanTempSource.Auto) => curveId switch
    {
        null => "La placa decide",
        "silent" => "Bajo ruido",
        "balanced" => "Día a día",
        "performance" => "Para jugar",
        "max" => "Siempre al 100 %",
        _ => source == FanTempSource.Auto ? "Tu curva" : "Mira " + SourceName(source),
    };

    public static string? Description(string? curveId) => curveId switch
    {
        null => "La placa y la gráfica deciden, como sin Aethervents.",
        "silent" => "Lo más bajos posible: 30 % hasta 40 °C y suben poco a poco. Para trabajar o ver vídeos.",
        "balanced" => "Equilibrio entre ruido y temperatura: 35 % en reposo y 100 % a 85 °C.",
        "performance" => "Más aire desde el principio: 50 % en reposo y 100 % a 75 °C. Para jugar.",
        "max" => "Todos al 100 %. Para enfriar rápido; es lo más ruidoso.",
        _ => null,
    };
}
