namespace Aethervents.Core.Sensors;

/// <summary>Valores principales para el Dashboard, elegidos entre todos los sensores.</summary>
public sealed record SensorSummary(
    ComponentSummary? Cpu,
    ComponentSummary? Gpu,
    MemorySummary? Memory,
    FanReading[] Fans,
    DriveReading[] Drives)
{
    public static SensorSummary From(SensorSnapshot snapshot)
    {
        var finder = new Finder(snapshot);

        ComponentSummary? cpu = null;
        if (finder.FirstHardware(HardwareKind.Cpu) is { } cpuIdx)
        {
            cpu = new ComponentSummary(
                snapshot.Hardware[cpuIdx].Name,
                finder.Pick(cpuIdx, SensorKind.Temperature, "CPU Package", "Core Max", "Core Average", "Tctl/Tdie", "Tdie", "CPU"),
                finder.Pick(cpuIdx, SensorKind.Load, "CPU Total"),
                finder.Pick(cpuIdx, SensorKind.Power, "CPU Package", "Package"),
                finder.MaxOf(cpuIdx, SensorKind.Clock, name => name.StartsWith("Core #", StringComparison.Ordinal)
                                                              || name.StartsWith("P-Core", StringComparison.Ordinal)),
                null);
        }

        ComponentSummary? gpu = null;
        if (finder.FirstHardware(HardwareKind.Gpu) is { } gpuIdx)
        {
            gpu = new ComponentSummary(
                snapshot.Hardware[gpuIdx].Name,
                finder.Pick(gpuIdx, SensorKind.Temperature, "GPU Core", "GPU"),
                finder.Pick(gpuIdx, SensorKind.Load, "GPU Core", "D3D 3D"),
                finder.Pick(gpuIdx, SensorKind.Power, "GPU Package", "GPU Power"),
                finder.Pick(gpuIdx, SensorKind.Clock, "GPU Core"),
                finder.Pick(gpuIdx, SensorKind.Temperature, "GPU Hot Spot"));
        }

        MemorySummary? memory = null;
        if (finder.PhysicalMemory() is { } memIdx)
        {
            var used = finder.Pick(memIdx, SensorKind.Data, "Memory Used");
            var available = finder.Pick(memIdx, SensorKind.Data, "Memory Available");
            var load = finder.Pick(memIdx, SensorKind.Load, "Memory");
            if (used is not null || load is not null)
                memory = new MemorySummary(used, used?.Value + available?.Value, load);
        }

        var fans = snapshot.Sensors
            .Where(s => s.Kind == SensorKind.Fan && s.Value is not null)
            .Select(s => new FanReading(s, snapshot.Hardware[s.Hw].Kind == HardwareKind.Gpu
                ? $"GPU · {s.Name}" : s.Name, snapshot.Hardware[s.Hw].Kind))
            .ToArray();

        var drives = snapshot.Hardware
            .Select((hw, i) => (hw, i))
            .Where(x => x.hw.Kind == HardwareKind.Storage)
            .Select(x => new DriveReading(x.hw.Name, finder.Pick(x.i, SensorKind.Temperature, "Temperature", "Composite Temperature")
                                                    ?? finder.MaxOf(x.i, SensorKind.Temperature, _ => true),
                finder.Pick(x.i, SensorKind.Load, "Used Space")))
            .ToArray();

        return new SensorSummary(cpu, gpu, memory, fans, drives);
    }

    /// <summary>Búsqueda de sensores por componente y nombre, incluidos los subcomponentes.</summary>
    private sealed class Finder(SensorSnapshot snapshot)
    {
        public int? FirstHardware(HardwareKind kind)
        {
            for (int i = 0; i < snapshot.Hardware.Length; i++)
                if (snapshot.Hardware[i].Kind == kind)
                    return i;
            return null;
        }

        /// <summary>
        /// La memoria física («Total Memory»). LibreHardwareMonitor también ofrece «Virtual Memory»
        /// (física más archivo de paginación), que daría más GB de los que tiene el equipo,
        /// y un componente por cada módulo, que solo informa de su capacidad.
        /// </summary>
        public int? PhysicalMemory()
        {
            int? fallback = null;
            for (int i = 0; i < snapshot.Hardware.Length; i++)
            {
                if (snapshot.Hardware[i].Kind != HardwareKind.Memory)
                    continue;
                if (string.Equals(snapshot.Hardware[i].Name, "Total Memory", StringComparison.OrdinalIgnoreCase))
                    return i;
                if (fallback is null
                    && !snapshot.Hardware[i].Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                    && Pick(i, SensorKind.Data, "Memory Used") is not null)
                    fallback = i;
            }
            return fallback;
        }

        /// <summary>Primer sensor con lectura cuyo nombre coincide, en el orden de preferencia dado.</summary>
        public SensorReading? Pick(int hw, SensorKind kind, params string[] names)
        {
            foreach (var name in names)
                foreach (var s in snapshot.Sensors)
                    if (s.Kind == kind && s.Value is not null && BelongsTo(s.Hw, hw)
                        && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                        return s;
            return null;
        }

        public SensorReading? MaxOf(int hw, SensorKind kind, Func<string, bool> nameFilter) =>
            snapshot.Sensors
                .Where(s => s.Kind == kind && s.Value is not null && BelongsTo(s.Hw, hw) && nameFilter(s.Name))
                .MaxBy(s => s.Value);

        private bool BelongsTo(int sensorHw, int hw)
        {
            for (int i = sensorHw, guard = 0; i >= 0 && guard < 8; i = snapshot.Hardware[i].Parent, guard++)
                if (i == hw)
                    return true;
            return false;
        }
    }
}

public sealed record ComponentSummary(
    string Name,
    SensorReading? Temperature,
    SensorReading? Load,
    SensorReading? Power,
    SensorReading? Clock,
    SensorReading? HotSpot);

/// <summary>Memoria en GB y porcentaje de uso.</summary>
public sealed record MemorySummary(SensorReading? Used, float? TotalGb, SensorReading? Load);

/// <summary><see cref="Hardware"/> es el tipo de componente al que pertenece el ventilador.</summary>
public sealed record FanReading(SensorReading Sensor, string Label, HardwareKind Hardware = HardwareKind.Other);

/// <summary>Un disco: nombre, temperatura y espacio ocupado (porcentaje), si el disco los da.</summary>
public sealed record DriveReading(string Name, SensorReading? Temperature, SensorReading? UsedSpace = null);
