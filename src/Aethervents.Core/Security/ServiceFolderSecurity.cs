using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Aethervents.Core.Security;

/// <summary>
/// Permisos de %ProgramData%\Aethervents. Ahí están las bombas protegidas, las curvas y los ajustes del servicio,
/// así que solo pueden cambiarlos SYSTEM y los administradores. El resto de usuarios solo puede leer.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ServiceFolderSecurity
{
    private const InheritanceFlags Everything = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    /// <summary>Crea la carpeta si falta, le pone permisos propios (sin heredar) y quita los permisos sueltos de lo que hay dentro.</summary>
    public static void Apply(string folder)
    {
        var dir = Directory.CreateDirectory(folder);

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(Rule(LocalSystem, FileSystemRights.FullControl));
        security.AddAccessRule(Rule(Administrators, FileSystemRights.FullControl));
        security.AddAccessRule(Rule(Users, FileSystemRights.ReadAndExecute));
        dir.SetAccessControl(security);
        TryMakeAdministratorsOwner(dir);

        // Lo que hay dentro pasa a heredar solo de la carpeta. Los enlaces se saltan para no tocar nada de fuera.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var item in dir.EnumerateFileSystemInfos("*", options))
        {
            if (item is DirectoryInfo sub)
            {
                var s = sub.GetAccessControl();
                RemoveExplicitRules(s);
                sub.SetAccessControl(s);
            }
            else if (item is FileInfo file)
            {
                var s = file.GetAccessControl();
                RemoveExplicitRules(s);
                file.SetAccessControl(s);
            }
            TryMakeAdministratorsOwner(item);
        }
    }

    private static FileSystemAccessRule Rule(SecurityIdentifier who, FileSystemRights rights) =>
        new(who, rights, Everything, PropagationFlags.None, AccessControlType.Allow);

    private static void RemoveExplicitRules(FileSystemSecurity security)
    {
        security.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
        foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier)))
            security.RemoveAccessRuleSpecific(rule);
    }

    /// <summary>
    /// El dueño de un archivo siempre puede cambiar sus permisos, así que lo que hubiera creado otro usuario pasa a
    /// ser de los administradores. Solo funciona como SYSTEM o administrador; si no se puede, se deja como está.
    /// </summary>
    private static void TryMakeAdministratorsOwner(FileSystemInfo item)
    {
        try
        {
            if (item is DirectoryInfo dir)
            {
                var s = new DirectorySecurity();
                s.SetOwner(Administrators);
                dir.SetAccessControl(s);
            }
            else if (item is FileInfo file)
            {
                var s = new FileSecurity();
                s.SetOwner(Administrators);
                file.SetAccessControl(s);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or PrivilegeNotHeldException or IOException)
        {
            // Sin privilegios (por ejemplo, en desarrollo): el dueño se queda igual.
        }
    }
}
