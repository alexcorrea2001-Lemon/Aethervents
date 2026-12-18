namespace Aethervents.Core.Sensors;

/// <summary>Tipo de magnitud que mide un sensor.</summary>
public enum SensorKind
{
    Temperature,
    Fan,
    Load,
    Clock,
    Power,
    Voltage,
    Control,
    Data,
    Other,
}

/// <summary>Tipo de componente al que pertenece un sensor.</summary>
public enum HardwareKind
{
    Cpu,
    Gpu,
    Memory,
    Motherboard,
    SuperIo,
    Storage,
    Other,
    /// <summary>Refrigeración líquida o controladora de ventiladores por USB.</summary>
    Cooler,
}

/// <summary>Componente del equipo. <see cref="Parent"/> es el índice del componente padre, o -1.</summary>
public sealed record HardwareInfo(string Id, string Name, HardwareKind Kind, int Parent = -1);

/// <summary>
/// Lectura de un sensor. <see cref="Hw"/> es el índice de su componente en <see cref="SensorSnapshot.Hardware"/>.
/// <see cref="Value"/> es null cuando no hay lectura o la lectura no es creíble (sonda sin conectar).
/// </summary>
public sealed record SensorReading(
    string Id, int Hw, string Name, SensorKind Kind, float? Value, float? Min = null, float? Max = null);

/// <summary>Estado de todos los sensores en un instante.</summary>
public sealed record SensorSnapshot(
    DateTimeOffset TakenAtUtc, int IntervalMs, HardwareInfo[] Hardware, SensorReading[] Sensors)
{
    public static SensorSnapshot Empty { get; } = new(DateTimeOffset.MinValue, 2000, [], []);
}

/// <summary>Petición de historial: unos pocos sensores, los últimos segundos.</summary>
public sealed record SensorHistoryRequest(string[] SensorIds, int Seconds);

/// <summary>
/// Valores de un sensor, del más antiguo al más reciente. Los huecos son null. En el historial largo, cada valor es la
/// media de un tramo y <see cref="Max"/> el pico de ese tramo.
/// </summary>
public sealed record SensorSeries(string SensorId, float?[] Values, float?[]? Max = null);

/// <summary>Historial reciente. Los puntos están separados <see cref="IntervalMs"/> y el último es de <see cref="EndUtc"/>.</summary>
public sealed record SensorHistory(DateTimeOffset EndUtc, int IntervalMs, SensorSeries[] Series);
