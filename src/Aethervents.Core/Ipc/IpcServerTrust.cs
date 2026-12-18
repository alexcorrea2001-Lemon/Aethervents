using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Aethervents.Core.Ipc;

/// <summary>
/// ¿El canal al que se ha conectado la app lo creó el servicio de verdad? Si el servicio está parado, cualquier
/// programa podría crear un canal con el mismo nombre y darle datos falsos a la app (por ejemplo, temperaturas
/// bajas para que no salten los avisos). El servicio corre como SYSTEM, así que el dueño del canal tiene que ser
/// SYSTEM o el grupo Administradores; un programa normal solo puede crearlo a su nombre.
/// </summary>
[SupportedOSPlatform("windows")]
public static class IpcServerTrust
{
    public static bool IsTrustedOwner(SecurityIdentifier? owner) =>
        owner is not null
        && (owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));

    /// <summary>Dueño del canal, o null si no se puede leer.</summary>
    public static SecurityIdentifier? ReadOwner(PipeStream pipe)
    {
        try
        {
            return pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException or IdentityNotMappedException)
        {
            return null;
        }
    }
}
