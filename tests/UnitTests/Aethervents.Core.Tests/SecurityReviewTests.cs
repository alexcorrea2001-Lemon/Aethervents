using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Aethervents.Core;
using Aethervents.Core.Ipc;

namespace Aethervents.Core.Tests;

/// <summary>Pruebas de la revisión de seguridad (A5).</summary>
[SupportedOSPlatform("windows")]
public class SecurityReviewTests
{
    [Fact]
    public void Solo_se_confia_en_un_canal_creado_por_el_sistema_o_un_administrador()
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.True(IpcServerTrust.IsTrustedOwner(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)));
        Assert.True(IpcServerTrust.IsTrustedOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)));
        Assert.False(IpcServerTrust.IsTrustedOwner(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null)));
        Assert.False(IpcServerTrust.IsTrustedOwner(new SecurityIdentifier(WellKnownSidType.WorldSid, null)));
        Assert.False(IpcServerTrust.IsTrustedOwner(new SecurityIdentifier("S-1-5-21-1000-2000-3000-1001")));
        Assert.False(IpcServerTrust.IsTrustedOwner(null));
    }

    [Fact]
    public async Task Se_puede_leer_quien_creo_el_canal()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string name = "aethervents-prueba-" + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var waiting = server.WaitForConnectionAsync();
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        await waiting;

        var owner = IpcServerTrust.ReadOwner(client);

        Assert.NotNull(owner);
    }

    [Fact]
    public void Las_herramientas_de_windows_se_lanzan_con_ruta_completa()
    {
        string sc = SystemTools.PathOf("sc.exe");

        Assert.True(Path.IsPathRooted(sc));
        Assert.EndsWith(Path.DirectorySeparatorChar + "sc.exe", sc, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void El_instalador_no_lanza_programas_sin_ruta_completa()
    {
        // Un «sc.exe» o «tasklist» sin ruta se busca primero en la carpeta actual, que suele ser Descargas:
        // un programa con ese nombre dejado ahí se ejecutaría como administrador durante la instalación.
        string iss = File.ReadAllText(Path.Combine(RepoRoot(), "installers", "Aethervents.iss"));
        var calls = Regex.Matches(iss, @"Capture\('([^']*)'\)").Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(calls);
        Assert.All(calls, command => Assert.StartsWith("{sys}\\", command));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Aethervents.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
    }
}
