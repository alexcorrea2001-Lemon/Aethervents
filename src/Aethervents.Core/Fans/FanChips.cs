namespace Aethervents.Core.Fans;

/// <summary>
/// Qué chips de LibreHardwareMonitor (por el nombre de su <c>HardwareType</c>) tienen ventiladores que Aethervents controla,
/// en qué orden se listan y qué canales son bombas por su nombre.
/// </summary>
public static class FanChips
{
    /// <summary>
    /// Chip de la placa (cualquier marca), gráficas NVIDIA y AMD, y refrigeraciones líquidas por USB (Corsair, NZXT…).
    /// Fuera: el controlador embebido (portátiles, algunas ASUS) y las gráficas Intel, que no se han validado.
    /// </summary>
    public static bool IsControllable(string hardwareType) =>
        hardwareType is "SuperIO" or "GpuNvidia" or "GpuAmd" or "Cooler";

    public static bool IsGpu(string hardwareType) => hardwareType is "GpuNvidia" or "GpuAmd" or "GpuIntel";

    /// <summary>Placa primero, después la refrigeración líquida y al final las gráficas.</summary>
    public static int Order(string hardwareType) => hardwareType switch
    {
        "SuperIO" => 0,
        "Cooler" => 1,
        _ => 2,
    };

    /// <summary>Un canal que se llama «Pump» (o «Bomba») es una bomba: nunca se controla, solo se vigila.</summary>
    public static bool IsPumpName(string sensorName) =>
        sensorName.Contains("pump", StringComparison.OrdinalIgnoreCase)
        || sensorName.Contains("bomba", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// ¿Se ha probado este chip con Aethervents? Solo el del equipo de referencia: el Nuvoton NCT6798D de la placa y las
    /// gráficas NVIDIA (todas usan la misma API). Sin dato del chip no se marca nada.
    /// </summary>
    public static bool IsTested(string? chipId) =>
        chipId is null
        || chipId.StartsWith("/lpc/nct6798d/", StringComparison.OrdinalIgnoreCase)
        || chipId.StartsWith("/gpu-nvidia/", StringComparison.OrdinalIgnoreCase);
}
