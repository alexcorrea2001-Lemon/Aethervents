using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows;
using Aethervents.Core.Ipc;

namespace Aethervents.UI.Services;

/// <summary>
/// «No es una bomba» quita una protección, así que el servicio solo lo acepta de un administrador (S5/A3).
/// Si la app no tiene permisos elevados, se abre otra vez con el aviso de Windows solo para esta orden.
/// La confirmación se hace en esa copia elevada: así, aunque otro programa la abra, el usuario ve siempre el aviso.
/// </summary>
public static class PumpUnlock
{
    public static bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public static bool Confirm(string name) =>
        System.Windows.MessageBox.Show(
            $"¿Seguro que «{name}» no es la bomba de una refrigeración líquida?\n\n"
            + "Si es una bomba y la bajas de velocidad, el procesador se puede calentar en pocos minutos. "
            + "Si más adelante gira como una bomba (más de 2500 RPM), Aethervents la volverá a proteger sola.\n\n"
            + "El ventilador quedará en manos de la BIOS hasta que elijas qué sigue.",
            "No es una bomba", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
        == MessageBoxResult.Yes;

    /// <summary>Abre la copia con permisos y espera a que acabe. Devuelve un mensaje si no se pudo, o null.</summary>
    public static async Task<string?> RunElevatedAsync(string controlId)
    {
        string? exe = Environment.ProcessPath;
        if (exe is null || controlId.Contains('"'))
            return "No se pudo pedir el permiso de administrador.";
        var args = ElevatedCommand.Arguments(controlId);
        var start = new ProcessStartInfo(exe, $"{args[0]} \"{args[1]}\"") { UseShellExecute = true, Verb = "runas" };
        try
        {
            using var process = Process.Start(start);
            if (process is null)
                return "No se pudo pedir el permiso de administrador.";
            await process.WaitForExitAsync();
            // La copia elevada ya ha mostrado su propio mensaje si algo fue mal.
            return null;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return "No se dio el permiso de administrador: no ha cambiado nada.";
        }
        catch (Win32Exception)
        {
            return "No se pudo pedir el permiso de administrador.";
        }
    }

    /// <summary>Lo que hace la copia elevada: confirmar, mandar la orden y cerrarse.</summary>
    public static async Task<int> RunAsElevatedCopyAsync(string controlId)
    {
        IpcClient.RequireTrustedServer = true;
        var status = await FanClient.GetStatusAsync();
        string name = status?.Channels.FirstOrDefault(c => c.ControlId == controlId)?.Name ?? "este ventilador";
        if (!Confirm(name))
            return 0;
        var result = await FanClient.UnlockPumpAsync(controlId);
        if (result.Error is null)
            return 0;
        System.Windows.MessageBox.Show(result.Error, "No es una bomba", MessageBoxButton.OK, MessageBoxImage.Warning);
        return 1;
    }
}
