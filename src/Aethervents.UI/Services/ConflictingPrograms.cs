using System.Diagnostics;

namespace Aethervents.UI.Services;

/// <summary>
/// Programas de otros fabricantes que también controlan las luces: si están abiertos, pisan los colores de Aethervents
/// (o los de OpenRGB) y las luces parpadean entre uno y otro.
/// </summary>
public static class ConflictingPrograms
{
    /// <summary>Nombre que se enseña y cómo se reconoce su proceso (el nombre del proceso, sin «.exe»).</summary>
    private static readonly (string Display, Func<string, bool> Matches)[] Programs =
    [
        ("Armoury Crate", n => n.StartsWith("ArmouryCrate", StringComparison.OrdinalIgnoreCase)
                              || n.Equals("LightingService", StringComparison.OrdinalIgnoreCase)),
        ("RGB Fusion", n => n.StartsWith("RGBFusion", StringComparison.OrdinalIgnoreCase)),
        ("Gigabyte Control Center", n => n.StartsWith("GigabyteControlCenter", StringComparison.OrdinalIgnoreCase)
                                         || n.Equals("GCC", StringComparison.OrdinalIgnoreCase)),
    ];

    /// <summary>Los programas de la lista que están abiertos ahora.</summary>
    public static string[] FindRunning()
    {
        var found = new List<string>();
        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return [];
        }

        try
        {
            var names = processes.Select(p => p.ProcessName).ToArray();
            foreach (var (display, matches) in Programs)
                if (names.Any(matches))
                    found.Add(display);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Un proceso que se cierra mientras se lee: se vuelve a comprobar en la siguiente vuelta.
        }
        finally
        {
            foreach (var p in processes)
                p.Dispose();
        }
        return [.. found];
    }

    /// <summary>Frase para el aviso, o null si no hay ninguno abierto.</summary>
    public static string? Describe(IReadOnlyList<string> running) => running.Count == 0
        ? null
        : $"{Join(running)} {(running.Count == 1 ? "está abierto" : "están abiertos")}: también {(running.Count == 1 ? "controla" : "controlan")} " +
          "las luces y puede pisar los colores de Aethervents. Ciérralo, y desactiva su servicio de iluminación si lo tiene, para que no se peleen.";

    private static string Join(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} y {names[^1]}";
}
