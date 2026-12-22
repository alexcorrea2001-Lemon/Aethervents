namespace Aethervents.Core.Sensors;

/// <summary>
/// El servicio da como mucho <see cref="SensorHistoryBuffer.MaxSensorsPerRequest"/> sensores por petición: con más
/// en la gráfica se pide por partes y aquí se juntan.
/// </summary>
public static class HistoryMerge
{
    public static SensorHistory? Join(IReadOnlyList<SensorHistory> parts) => parts.Count switch
    {
        0 => null,
        1 => parts[0],
        _ => parts[^1] with { EndUtc = parts.Max(p => p.EndUtc), Series = parts.SelectMany(p => p.Series).ToArray() },
    };
}
