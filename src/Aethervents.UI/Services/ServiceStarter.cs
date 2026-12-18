using System.ComponentModel;
using System.Diagnostics;

namespace Aethervents.UI.Services;

/// <summary>Arranca el servicio de Windows «Aethervents» con permiso de administrador (Windows lo pide).</summary>
public static class ServiceStarter
{
    /// <summary>Devuelve null si se lanzó el arranque, o el motivo si no se pudo.</summary>
    public static string? Start()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Aethervents.Core.SystemTools.PathOf("sc.exe"), "start Aethervents")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (process is null)
                return "No se pudo arrancar el servicio.";
            process.WaitForExit(15000);
            // 1056: ya estaba en marcha. 1060: no está instalado.
            return process.ExitCode switch
            {
                0 or 1056 => null,
                1060 => "El servicio no está instalado: vuelve a ejecutar el instalador.",
                _ => $"No se pudo arrancar el servicio (código {process.ExitCode}).",
            };
        }
        catch (Win32Exception)
        {
            return "Cancelado: hace falta aceptar el permiso de administrador.";
        }
    }
}
