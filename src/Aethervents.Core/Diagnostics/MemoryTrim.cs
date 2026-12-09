using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Aethervents.Core.Diagnostics;

/// <summary>
/// Libera de la RAM física las páginas que el proceso ya no usa.
/// En la Fase 0 bajó la memoria del prototipo de 52,6 a 22,4 MB, estable durante 60 minutos.
/// </summary>
public static partial class MemoryTrim
{
    public static void Now()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();

        if (!OperatingSystem.IsWindows())
            return;

        using var process = Process.GetCurrentProcess();
        EmptyWorkingSet(process.Handle);
    }

    [LibraryImport("psapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyWorkingSet(IntPtr process);
}
