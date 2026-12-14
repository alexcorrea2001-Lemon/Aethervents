using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Aethervents.Core.Diagnostics;

/// <summary>
/// Memoria de un proceso con la misma medida que el objetivo de la Fase 0: memoria privada en uso (Private Working Set).
/// </summary>
public static partial class ProcessUsage
{
    /// <returns>MB, o null si no se puede leer (fuera de Windows o sin permiso).</returns>
    public static double? PrivateWorkingSetMb(Process? process = null)
    {
        if (!OperatingSystem.IsWindows())
            return null;
        try
        {
            var current = process ?? Process.GetCurrentProcess();
            try
            {
                var counters = new ProcessMemoryCountersEx2 { Cb = (uint)Marshal.SizeOf<ProcessMemoryCountersEx2>() };
                if (!GetProcessMemoryInfo(current.Handle, ref counters, counters.Cb))
                    return null;
                return counters.PrivateWorkingSetSize / 1024d / 1024d;
            }
            finally
            {
                if (process is null)
                    current.Dispose();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx2
    {
        public uint Cb;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
        public nuint PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [LibraryImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessMemoryInfo(IntPtr process, ref ProcessMemoryCountersEx2 counters, uint size);
}

/// <summary>CPU de un proceso entre dos lecturas, en porcentaje de todo el equipo (0–100).</summary>
public sealed class CpuMeter
{
    private TimeSpan? _lastCpu;
    private TimeSpan _lastWall;

    /// <param name="cpuTotal">Tiempo de CPU acumulado del proceso.</param>
    /// <param name="wall">Reloj (cualquier origen, siempre creciente).</param>
    /// <returns>0 en la primera lectura.</returns>
    public double Sample(TimeSpan cpuTotal, TimeSpan wall, int cores)
    {
        double percent = _lastCpu is { } lastCpu ? Percent(cpuTotal - lastCpu, wall - _lastWall, cores) : 0;
        _lastCpu = cpuTotal;
        _lastWall = wall;
        return percent;
    }

    public static double Percent(TimeSpan cpuDelta, TimeSpan wallDelta, int cores)
    {
        if (cores <= 0 || wallDelta <= TimeSpan.Zero || cpuDelta <= TimeSpan.Zero)
            return 0;
        return Math.Clamp(cpuDelta.TotalSeconds / wallDelta.TotalSeconds / cores * 100, 0, 100);
    }
}
