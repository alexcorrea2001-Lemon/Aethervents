using Aethervents.Core.Updates;

namespace Aethervents.Core.Tests;

public class UpdateCheckTests
{
    [Theory]
    [InlineData("v1.0.0", "1.0.0")]
    [InlineData("v.1.0.0", "1.0.0")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("V1.1", "1.1.0")]
    [InlineData("1.1.0+abc123", "1.1.0")]
    public void Entiende_las_etiquetas_y_versiones(string text, string expected)
    {
        Assert.Equal(Version.Parse(expected), UpdateCheck.ParseVersion(text));
    }

    [Theory]
    [InlineData("ultima")]
    [InlineData("")]
    [InlineData("v")]
    public void Una_etiqueta_sin_version_no_vale(string text)
    {
        Assert.Null(UpdateCheck.ParseVersion(text));
    }

    [Theory]
    [InlineData("1.0.0", "v1.1.0", true)]
    [InlineData("1.1.0", "v.1.0.0", false)]
    [InlineData("1.1.0", "v1.1.0", false)]
    [InlineData("1.0.0+abc", "v1.0.1", true)]
    public void Hay_version_nueva_solo_si_es_mayor(string current, string latestTag, bool expected)
    {
        Assert.Equal(expected, UpdateCheck.IsNewer(current, latestTag));
    }

    [Fact]
    public void Lee_la_ultima_version_y_su_instalador()
    {
        const string json = """
            {
              "tag_name": "v1.1.0",
              "html_url": "https://github.com/alexcorrea2001-Lemon/Aethervents/releases/tag/v1.1.0",
              "prerelease": false,
              "assets": [
                { "name": "Aethervents-portable-win-x64.zip", "browser_download_url": "https://example.test/portable.zip" },
                { "name": "Aethervents-Setup-1.1.0.exe", "browser_download_url": "https://example.test/setup.exe" }
              ]
            }
            """;

        var release = UpdateCheck.ParseRelease(json);

        Assert.NotNull(release);
        Assert.Equal("v1.1.0", release.Tag);
        Assert.Equal("https://example.test/setup.exe", release.SetupUrl);
        Assert.Equal("Aethervents-Setup-1.1.0.exe", release.SetupName);
        Assert.Contains("/releases/tag/v1.1.0", release.PageUrl);
    }

    [Fact]
    public void Sin_instalador_o_json_roto_no_hay_release()
    {
        Assert.Null(UpdateCheck.ParseRelease("""{ "tag_name": "v1.1.0", "assets": [] }"""));
        Assert.Null(UpdateCheck.ParseRelease("no es json"));
    }

    [Fact]
    public void Solo_descarga_desde_github()
    {
        Assert.True(UpdateCheck.IsTrustedDownload("https://github.com/alexcorrea2001-Lemon/Aethervents/releases/download/v1.1.0/Aethervents-Setup-1.1.0.exe"));
        Assert.False(UpdateCheck.IsTrustedDownload("https://example.test/setup.exe"));
        Assert.False(UpdateCheck.IsTrustedDownload("http://github.com/x.exe"));
    }
    private const string HolaSha256 = "b221d9dbb083a7f33428d7c2a3c3198ae925614d70210e28716ccaa7cd4ddb79";

    [Fact]
    public void Lee_la_huella_que_da_github_para_el_instalador()
    {
        string json = $$"""
            {
              "tag_name": "v1.1.1",
              "assets": [
                { "name": "Aethervents-Setup-1.1.1.exe", "browser_download_url": "https://github.com/x/setup.exe",
                  "digest": "sha256:{{HolaSha256.ToUpperInvariant()}}" }
              ]
            }
            """;

        var release = UpdateCheck.ParseRelease(json);

        Assert.NotNull(release);
        Assert.Equal(HolaSha256, release.Sha256);
    }

    [Fact]
    public void Sin_huella_de_github_usa_el_archivo_sha256_publicado()
    {
        const string json = """
            {
              "tag_name": "v1.1.1",
              "assets": [
                { "name": "Aethervents-Setup-1.1.1.exe.sha256", "browser_download_url": "https://github.com/x/setup.exe.sha256" },
                { "name": "Aethervents-Setup-1.1.1.exe", "browser_download_url": "https://github.com/x/setup.exe" }
              ]
            }
            """;

        var release = UpdateCheck.ParseRelease(json);

        Assert.NotNull(release);
        Assert.Equal("Aethervents-Setup-1.1.1.exe", release.SetupName);
        Assert.Null(release.Sha256);
        Assert.Equal("https://github.com/x/setup.exe.sha256", release.Sha256Url);
    }

    [Fact]
    public void Una_huella_mal_formada_se_ignora()
    {
        const string json = """
            {
              "tag_name": "v1.1.1",
              "assets": [
                { "name": "Aethervents-Setup-1.1.1.exe", "browser_download_url": "https://github.com/x/setup.exe", "digest": "sha256:no-es-hex" }
              ]
            }
            """;

        Assert.Null(UpdateCheck.ParseRelease(json)!.Sha256);
    }

    [Theory]
    [InlineData(HolaSha256 + "  Aethervents-Setup-1.1.1.exe\r\n", HolaSha256)]
    [InlineData("B221D9DBB083A7F33428D7C2A3C3198AE925614D70210E28716CCAA7CD4DDB79", HolaSha256)]
    [InlineData("hola", null)]
    [InlineData("", null)]
    public void Lee_el_archivo_de_huella(string content, string? expected)
    {
        Assert.Equal(expected, UpdateCheck.ParseHashFile(content));
    }

    [Fact]
    public void Comprueba_la_huella_del_archivo_descargado()
    {
        using var hola = new MemoryStream("hola"u8.ToArray());
        using var otro = new MemoryStream("adios"u8.ToArray());

        Assert.True(UpdateCheck.MatchesSha256(hola, HolaSha256.ToUpperInvariant()));
        Assert.False(UpdateCheck.MatchesSha256(otro, HolaSha256));
        Assert.False(UpdateCheck.MatchesSha256(new MemoryStream("hola"u8.ToArray()), ""));
    }
}
