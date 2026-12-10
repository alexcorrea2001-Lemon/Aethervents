using System.Text.RegularExpressions;

namespace Aethervents.Core.Sensors;

/// <summary>
/// Decide qué sensores son «de ruido»: técnicos, repetidos o sin nombre, que se ocultan por defecto
/// pero siguen disponibles activando «Mostrar ocultos». El usuario puede forzar lo contrario en cada uno.
/// </summary>
public static partial class SensorNaming
{
    public static bool IsNoise(HardwareKind hardware, SensorKind kind, string name)
    {
        switch (hardware)
        {
            case HardwareKind.Gpu:
                // Motores internos de la gráfica (D3D Copy x6, Overlay, Security...). Solo se deja «D3D 3D».
                if (kind == SensorKind.Load && name.StartsWith("D3D", StringComparison.OrdinalIgnoreCase))
                    return !name.Equals("D3D 3D", StringComparison.OrdinalIgnoreCase);
                return false;

            case HardwareKind.Cpu:
                // Carga por hilo y por núcleo, y voltaje de cada núcleo: decenas de filas casi iguales.
                if (kind == SensorKind.Load && PerCoreLoad().IsMatch(name))
                    return true;
                if (kind == SensorKind.Voltage && PerCore().IsMatch(name))
                    return true;
                return false;

            case HardwareKind.SuperIo or HardwareKind.Motherboard:
                // Entradas sin nombre del chip: «Voltage #11»... no se sabe qué miden.
                return kind == SensorKind.Voltage && GenericName().IsMatch(name);

            default:
                return false;
        }
    }

    [GeneratedRegex(@"^CPU Core #\d+( Thread #\d+)?$")]
    private static partial Regex PerCoreLoad();

    [GeneratedRegex(@"^(P-Core|E-Core|CPU Core) #\d+$")]
    private static partial Regex PerCore();

    [GeneratedRegex(@"^Voltage #\d+$")]
    private static partial Regex GenericName();
}
