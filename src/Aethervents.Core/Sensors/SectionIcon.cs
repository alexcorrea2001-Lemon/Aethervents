namespace Aethervents.Core.Sensors;

/// <summary>
/// Icono (Segoe Fluent Icons) que va a la izquierda del título de cada apartado de Monitorización:
/// termómetro en Temperaturas, rayo en Potencia… Los ventiladores no tienen icono en la fuente
/// y usan el dibujo de la app (<see cref="UsesFanDrawing"/>).
/// </summary>
public static class SectionIcon
{
    public static bool UsesFanDrawing(SensorKind kind) => kind == SensorKind.Fan;

    public static string Glyph(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "\uE9CA", // termómetro (el mismo que «Temperatura» en Iluminación)
        SensorKind.Load => "\uEC4A",        // medidor
        SensorKind.Clock => "\uE823",       // reloj
        SensorKind.Power => "\uE945",       // rayo
        SensorKind.Voltage => "\uE83F",     // pila
        SensorKind.Control => "\uE9E9",     // deslizadores
        SensorKind.Data => "\uEDA2",        // disco
        SensorKind.Fan => "",
        _ => "\uE9D9",                      // otros
    };

    public static string Glyph(HardwareKind kind) => kind switch
    {
        HardwareKind.Cpu => "\uE950",
        HardwareKind.Gpu => "\uE7F4",
        HardwareKind.Memory => "\uEEA1",
        HardwareKind.Motherboard or HardwareKind.SuperIo => "\uE964",
        HardwareKind.Storage => "\uEDA2",
        _ => "\uE7F8",
    };
}
