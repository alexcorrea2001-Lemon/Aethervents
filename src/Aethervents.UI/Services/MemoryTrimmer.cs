using System.Windows.Threading;
using Aethervents.Core.Diagnostics;

namespace Aethervents.UI.Services;

/// <summary>Libera la memoria de la ventana unos segundos después de cerrarla, cuando queda solo la bandeja.</summary>
public static class MemoryTrimmer
{
    private static DispatcherTimer? s_timer;

    public static void TrimSoon()
    {
        s_timer?.Stop();
        s_timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        s_timer.Tick += (_, _) =>
        {
            s_timer?.Stop();
            s_timer = null;
            MemoryTrim.Now();
        };
        s_timer.Start();
    }
}
