namespace Aethervents.Core.Sensors;

/// <summary>
/// Reglas para descartar lecturas imposibles. En la Fase 0 la placa de referencia mostraba
/// 7 °C y −12 °C en entradas sin sonda conectada: se tratan como "sin lectura".
/// </summary>
public static class SensorRules
{
    public const float MinTemperature = 10f;
    public const float MaxTemperature = 125f;
    public const float MaxFanRpm = 10_000f;
    public const float MaxVoltage = 30f;

    /// <summary>Devuelve el valor redondeado si es creíble, o null si no lo es.</summary>
    public static float? Sanitize(SensorKind kind, float? value)
    {
        if (value is not { } v || float.IsNaN(v) || float.IsInfinity(v))
            return null;

        bool plausible = kind switch
        {
            SensorKind.Temperature => v is >= MinTemperature and <= MaxTemperature,
            SensorKind.Fan => v is >= 0 and <= MaxFanRpm,
            SensorKind.Load or SensorKind.Control => v is >= 0 and <= 100.5f,
            SensorKind.Voltage => v is >= 0 and <= MaxVoltage,
            SensorKind.Clock or SensorKind.Power or SensorKind.Data => v >= 0,
            _ => true,
        };
        if (!plausible)
            return null;

        // Una o tres cifras decimales bastan y reducen el tamaño de los mensajes.
        return kind == SensorKind.Voltage ? MathF.Round(v, 3) : MathF.Round(v, 1);
    }

    /// <summary>
    /// Indica si «temperatura» es en realidad un valor de referencia y no una lectura:
    /// el margen hasta el límite del procesador («Distance to TjMax», en grados que faltan) y los
    /// umbrales que declara cada disco («Warning/Critical Temperature»). Mostrarlos como
    /// temperaturas haría creer que el equipo está caliente, así que el servicio no los envía.
    /// </summary>
    public static bool IsReferenceValue(SensorKind kind, string name) =>
        kind == SensorKind.Temperature
        && (name.EndsWith("Distance to TjMax", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Warning Temperature", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Critical Temperature", StringComparison.OrdinalIgnoreCase));

    /// <summary>Nivel de una temperatura para colorearla en la interfaz.</summary>
    public static TemperatureLevel LevelOf(float celsius, HardwareKind hardware) =>
        (hardware == HardwareKind.Storage ? (55f, 65f) : (70f, 85f)) switch
        {
            var (warn, _) when celsius < warn => TemperatureLevel.Normal,
            var (_, crit) when celsius < crit => TemperatureLevel.Warm,
            _ => TemperatureLevel.Hot,
        };
}

public enum TemperatureLevel
{
    Normal,
    Warm,
    Hot,
}
