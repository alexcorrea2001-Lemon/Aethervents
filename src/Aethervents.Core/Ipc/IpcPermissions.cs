using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Principal;

namespace Aethervents.Core.Ipc;

/// <summary>
/// Qué órdenes necesitan permiso de administrador (S5/A3). Solo «No es una bomba»: es la única que puede
/// quitar una protección. «Todo a la BIOS» es el botón de seguridad y no debe tener pasos de más.
/// </summary>
public static class IpcPermissions
{
    public static bool RequiresAdmin(string type) => type == IpcMessageTypes.FansUnlockPump;
}

public static class IpcErrors
{
    /// <summary>La app lo reconoce para pedir el permiso a Windows.</summary>
    public const string AdminRequired = "Hace falta permiso de administrador.";
}

/// <summary>¿Quien se ha conectado al canal es administrador con permisos elevados (aceptó el aviso de Windows)?</summary>
[SupportedOSPlatform("windows")]
public static class IpcCallerIdentity
{
    /// <summary>Solo funciona después de haber leído algo del cliente. Ante cualquier fallo, responde que no.</summary>
    public static bool IsAdmin(NamedPipeServerStream server)
    {
        bool admin = false;
        try
        {
            server.RunAsClient(() =>
            {
                using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
                admin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or SecurityException)
        {
            return false;
        }
        return admin;
    }
}

/// <summary>
/// La app se vuelve a abrir con permiso de administrador solo para mandar «No es una bomba» y cerrarse:
/// <c>Aethervents.exe --no-es-bomba &lt;id&gt;</c>.
/// </summary>
public static class ElevatedCommand
{
    public const string UnlockPumpFlag = "--no-es-bomba";

    public static string[] Arguments(string controlId) => [UnlockPumpFlag, controlId];

    public static bool TryParse(IReadOnlyList<string> args, out string controlId)
    {
        controlId = "";
        if (args.Count != 2 || args[0] != UnlockPumpFlag || string.IsNullOrWhiteSpace(args[1]))
            return false;
        controlId = args[1];
        return true;
    }
}
