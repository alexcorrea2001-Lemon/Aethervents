using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Aethervents.Core.Security;

namespace Aethervents.Core.Tests;

[SupportedOSPlatform("windows")]
public class ServiceFolderSecurityTests
{
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);
    private static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    private const FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData
        | FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes | FileSystemRights.Delete
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    [Fact]
    public void Solo_administradores_y_sistema_pueden_escribir_en_la_carpeta_del_servicio()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var folder = Path.Combine(Path.GetTempPath(), "aethervents-acl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "fans.json");
        File.WriteAllText(file, "{}");
        try
        {
            // Como si alguien hubiera dado permiso de escritura a todo el mundo.
            var open = new DirectorySecurity();
            open.AddAccessRule(new FileSystemAccessRule(Everyone, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(folder).SetAccessControl(open);
            var fileOpen = new FileInfo(file).GetAccessControl();
            fileOpen.AddAccessRule(new FileSystemAccessRule(Everyone, FileSystemRights.FullControl, AccessControlType.Allow));
            new FileInfo(file).SetAccessControl(fileOpen);

            ServiceFolderSecurity.Apply(folder);

            var dir = new DirectoryInfo(folder).GetAccessControl();
            Assert.True(dir.AreAccessRulesProtected);
            var dirRules = dir.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
            Assert.DoesNotContain(dirRules, r => r.IdentityReference.Equals(Everyone));
            Assert.DoesNotContain(dirRules, r => r.IdentityReference.Equals(Users) && (r.FileSystemRights & WriteRights) != 0);
            Assert.Contains(dirRules, r => r.IdentityReference.Equals(Admins) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));

            var fileRules = new FileInfo(file).GetAccessControl()
                .GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
            Assert.All(fileRules, r => Assert.True(r.IsInherited));
            Assert.DoesNotContain(fileRules, r => r.IdentityReference.Equals(Everyone));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
