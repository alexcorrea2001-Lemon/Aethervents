using System.Text.RegularExpressions;

namespace Aethervents.Core.Tests;

/// <summary>E1: la app y el servicio usan el .NET instalado en Windows en vez de llevar cada uno el suyo.</summary>
public class SmallerInstallTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([RepoRoot(), .. parts]));

    [Fact]
    public void La_CI_publica_sin_copiar_NET_dentro()
    {
        string build = Read(".github", "workflows", "build.yml");

        Assert.Equal(2, Regex.Matches(build, @"dotnet publish .*\r?\n\s+-c Release -r win-x64 --self-contained false").Count);
        Assert.DoesNotContain("--self-contained true", build);
    }

    [Fact]
    public void El_instalador_borra_la_version_anterior_que_llevaba_NET_dentro()
    {
        string iss = Read("installers", "Aethervents.iss");

        Assert.Contains("[InstallDelete]", iss);
        Assert.Contains(@"Type: filesandordirs; Name: ""{app}\Aplicacion""", iss);
        Assert.Contains(@"Type: filesandordirs; Name: ""{app}\Servicio""", iss);
    }

    [Fact]
    public void El_NET_de_Microsoft_solo_se_instala_si_su_huella_coincide()
    {
        string iss = Read("installers", "Aethervents.iss");

        // Se descarga con la huella SHA-256 que calculó la CI: si no coincide, Inno Setup no lo ejecuta.
        var downloads = Regex.Matches(iss, @"DownloadTemporaryFile\(([^;]*)\)").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(downloads);
        Assert.All(downloads, args => Assert.Contains("{#RuntimeSha256}", args));
        Assert.Contains("#error", iss); // sin huella, el instalador no compila
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Aethervents.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
    }
}
