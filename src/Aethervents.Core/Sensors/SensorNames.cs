using System.Text.RegularExpressions;

namespace Aethervents.Core.Sensors;

/// <summary>
/// Nombres en español de los sensores de LibreHardwareMonitor («Core Average» → «Media de núcleos»). Solo cambia lo que
/// se muestra: el nombre original sigue en el lápiz y en el diagnóstico. Lo que no está en la tabla se queda igual.
/// Los ventiladores no se traducen: «Fan #6» es el nombre del conector y el que se usa en Ventiladores.
/// </summary>
public static partial class SensorNames
{
    private static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal)
    {
        // Procesador
        ["Core Average"] = "Media de núcleos",
        ["Core Max"] = "Núcleo más caliente",
        ["CPU Package"] = "Encapsulado del procesador",
        ["CPU Core"] = "Núcleos del procesador",
        ["CPU Cores"] = "Núcleos del procesador",
        ["CPU Total"] = "Uso total",
        ["CPU Core Max"] = "Núcleo más usado",
        ["CPU Memory"] = "Memoria del procesador",
        ["CPU Platform"] = "Plataforma",
        ["CPU Graphics"] = "Gráficos integrados",
        ["CPU SA"] = "Agente del sistema",
        ["Bus Speed"] = "Velocidad del bus",
        ["Core (Tctl/Tdie)"] = "Procesador (Tctl/Tdie)",
        ["Core (Tctl)"] = "Procesador (Tctl)",
        ["Package"] = "Encapsulado",
        ["SoC"] = "SoC",

        // Tarjeta gráfica
        ["GPU Core"] = "Núcleo de la GPU",
        ["GPU Hot Spot"] = "Punto más caliente de la GPU",
        ["GPU Memory Junction"] = "Unión de la memoria de la GPU",
        ["GPU Memory"] = "Memoria de la GPU",
        ["GPU Memory Controller"] = "Controlador de memoria de la GPU",
        ["GPU Memory Used"] = "Memoria de la GPU usada",
        ["GPU Memory Free"] = "Memoria de la GPU libre",
        ["GPU Memory Total"] = "Memoria de la GPU total",
        ["GPU Video Engine"] = "Motor de vídeo de la GPU",
        ["GPU Bus"] = "Bus de la GPU",
        ["GPU Shader"] = "Sombreadores de la GPU",
        ["GPU Board Power"] = "Consumo de la tarjeta",
        ["GPU Power"] = "Consumo de la GPU",
        ["GPU Package"] = "Encapsulado de la GPU",
        ["GPU Core Voltage"] = "Voltaje del núcleo de la GPU",
        ["GPU PCIe Rx"] = "PCIe de la GPU (recibido)",
        ["GPU PCIe Tx"] = "PCIe de la GPU (enviado)",

        // Memoria
        ["Memory"] = "Uso de memoria",
        ["Memory Available"] = "Memoria libre",
        ["Memory Used"] = "Memoria usada",
        ["Virtual Memory"] = "Uso de memoria virtual",
        ["Virtual Memory Available"] = "Memoria virtual libre",
        ["Virtual Memory Used"] = "Memoria virtual usada",
        ["Capacity"] = "Capacidad",

        // Discos
        ["Composite Temperature"] = "Temperatura general",
        ["Temperature"] = "Temperatura",
        ["Read Activity"] = "Actividad de lectura",
        ["Write Activity"] = "Actividad de escritura",
        ["Total Activity"] = "Actividad total",
        ["Used Space"] = "Espacio usado",
        ["Data Read"] = "Datos leídos",
        ["Data Written"] = "Datos escritos",
        ["Read Rate"] = "Velocidad de lectura",
        ["Write Rate"] = "Velocidad de escritura",
        ["Available Spare"] = "Reserva disponible",
        ["Available Spare Threshold"] = "Umbral de la reserva",
        ["Percentage Used"] = "Desgaste",
        ["Remaining Life"] = "Vida restante",
        ["Power On Hours"] = "Horas encendido",
        ["Power On Count"] = "Veces encendido",

        // Placa base
        ["CMOS Battery"] = "Pila de la BIOS",
        ["VBAT"] = "Pila de la BIOS",
        ["+3V Standby"] = "+3V en reposo",
        ["CPU Termination"] = "Terminación del procesador",
        ["System"] = "Sistema",
        ["Motherboard"] = "Placa base",
        ["Chipset"] = "Chipset",

        // Red
        ["Data Uploaded"] = "Datos subidos",
        ["Data Downloaded"] = "Datos descargados",
        ["Upload Speed"] = "Velocidad de subida",
        ["Download Speed"] = "Velocidad de bajada",
        ["Network Utilization"] = "Uso de la red",
    };

    private static readonly Dictionary<string, string> D3D = new(StringComparer.Ordinal)
    {
        ["3D"] = "3D",
        ["Copy"] = "Copia",
        ["Video Decode"] = "Decodificar vídeo",
        ["Video Encode"] = "Codificar vídeo",
        ["Video Processing"] = "Procesar vídeo",
        ["Compute_0"] = "Cálculo",
        ["Compute_1"] = "Cálculo 2",
        ["Graphics_1"] = "Gráficos 2",
        ["Dedicated Memory Used"] = "Memoria dedicada usada",
        ["Shared Memory Used"] = "Memoria compartida usada",
    };

    private static readonly Dictionary<string, string> HardwareNames = new(StringComparer.Ordinal)
    {
        ["Virtual Memory"] = "Memoria virtual",
        ["Total Memory"] = "Memoria total",
        ["Generic Memory"] = "Memoria",
    };

    /// <summary>El nombre en español, o el mismo si no se conoce. Ventiladores y sus controles no se traducen.</summary>
    public static string Spanish(string name, SensorKind kind)
    {
        if (kind is SensorKind.Fan or SensorKind.Control || string.IsNullOrEmpty(name))
            return name;
        if (Exact.TryGetValue(name, out var exact))
            return exact;

        if (DistanceToTjMax().Match(name) is { Success: true } tj)
            return "Margen hasta TjMax · " + Spanish(tj.Groups["what"].Value, kind);
        if (CoreThread().Match(name) is { Success: true } ct)
            return $"Núcleo #{ct.Groups["core"].Value}, hilo #{ct.Groups["thread"].Value}";
        if (CpuCore().Match(name) is { Success: true } cc)
            return $"Núcleo #{cc.Groups["n"].Value}";
        if (HybridCore().Match(name) is { Success: true } hc)
            return $"Núcleo {hc.Groups["type"].Value} #{hc.Groups["n"].Value}";
        if (Numbered().Match(name) is { Success: true } nb)
            return $"{NumberedWord(nb.Groups["word"].Value)} #{nb.Groups["n"].Value}";
        if (name.StartsWith("D3D ", StringComparison.Ordinal))
        {
            string what = name[4..];
            return D3D.TryGetValue(what, out var d) ? $"{d} (Direct3D)" : name;
        }
        return name;
    }

    /// <summary>Nombres genéricos de componentes («Virtual Memory»). Los de modelos reales se quedan igual.</summary>
    public static string Hardware(string name) =>
        HardwareNames.TryGetValue(name, out var spanish) ? spanish : name;

    private static string NumberedWord(string word) => word switch
    {
        "Temperature" => "Temperatura",
        "Voltage" => "Voltaje",
        "Core" => "Núcleo",
        "CCD" => "CCD",
        _ => word,
    };

    [GeneratedRegex(@"^(?<what>.+) Distance to TjMax$")]
    private static partial Regex DistanceToTjMax();

    [GeneratedRegex(@"^CPU Core #(?<core>\d+) Thread #(?<thread>\d+)$")]
    private static partial Regex CoreThread();

    [GeneratedRegex(@"^CPU Core #(?<n>\d+)$")]
    private static partial Regex CpuCore();

    [GeneratedRegex(@"^(?<type>[PE])-Core #(?<n>\d+)$")]
    private static partial Regex HybridCore();

    [GeneratedRegex(@"^(?<word>Temperature|Voltage|Core) #(?<n>\d+)$")]
    private static partial Regex Numbered();
}
