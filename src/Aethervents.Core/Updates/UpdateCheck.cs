using System.Security.Cryptography;
using System.Text.Json;

namespace Aethervents.Core.Updates;

/// <summary>
/// La última versión publicada en GitHub y su instalador. <see cref="Sha256"/> es la huella que da GitHub;
/// si no la da, <see cref="Sha256Url"/> apunta al archivo «.sha256» publicado junto al instalador.
/// </summary>
public sealed record ReleaseInfo(string Tag, string PageUrl, string SetupName, string SetupUrl,
    string? Sha256 = null, string? Sha256Url = null);

/// <summary>
/// Comprueba en las Releases de GitHub si hay una versión más nueva. Solo se usa cuando el usuario
/// pulsa «Buscar actualizaciones»: Aethervents no se conecta a ningún sitio por su cuenta.
/// </summary>
public static class UpdateCheck
{
    public const string LatestReleaseApi = "https://api.github.com/repos/alexcorrea2001-Lemon/Aethervents/releases/latest";

    /// <summary>«v1.0.0», «v.1.0.0», «1.1» o «1.1.0+commit» → versión de tres números; null si no lo es.</summary>
    public static Version? ParseVersion(string text)
    {
        string s = text.Trim().TrimStart('v', 'V').TrimStart('.');
        int cut = s.IndexOfAny(['+', '-', ' ']);
        if (cut >= 0)
            s = s[..cut];
        string[] parts = s.Split('.');
        if (parts.Length is < 2 or > 3)
            return null;
        var numbers = new int[3];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0)
                return null;
        return new Version(numbers[0], numbers[1], numbers[2]);
    }

    public static bool IsNewer(string currentVersion, string latestTag) =>
        ParseVersion(currentVersion) is { } current && ParseVersion(latestTag) is { } latest && latest > current;

    /// <summary>Lee la respuesta de la API de GitHub; null si no es válida o no trae instalador.</summary>
    public static ReleaseInfo? ParseRelease(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("tag_name", out var tag) || tag.GetString() is not { Length: > 0 } tagName)
                return null;
            string page = root.TryGetProperty("html_url", out var html) ? html.GetString() ?? "" : "";
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                return null;
            ReleaseInfo? setup = null;
            var hashFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                string? url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (name is null || url is null)
                    continue;
                if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                    hashFiles[name[..^".sha256".Length]] = url;
                else if (setup is null
                    && name.StartsWith("Aethervents-Setup", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    string? digest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                    string? sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                        ? NormalizeSha256(digest["sha256:".Length..])
                        : null;
                    setup = new ReleaseInfo(tagName, page, name, url, sha);
                }
            }
            if (setup is not null && hashFiles.TryGetValue(setup.SetupName, out var hashUrl))
                setup = setup with { Sha256Url = hashUrl };
            return setup;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Solo se descargan instaladores de GitHub por HTTPS.</summary>
    public static bool IsTrustedDownload(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lee un archivo «.sha256» («huella  nombre»); null si no empieza por una huella válida.</summary>
    public static string? ParseHashFile(string content)
    {
        string first = content.Trim().Split((char[])[' ', '\t', '\r', '\n', '*'], 2, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? "";
        return NormalizeSha256(first);
    }

    /// <summary>¿El contenido tiene exactamente esa huella SHA-256? Una huella vacía o mal formada nunca coincide.</summary>
    public static bool MatchesSha256(Stream content, string expected)
    {
        if (NormalizeSha256(expected) is not { } wanted)
            return false;
        string actual = Convert.ToHexStringLower(SHA256.HashData(content));
        return string.Equals(actual, wanted, StringComparison.Ordinal);
    }

    /// <summary>64 caracteres hexadecimales, en minúsculas; null si no lo es.</summary>
    private static string? NormalizeSha256(string? text)
    {
        string s = (text ?? "").Trim();
        return s.Length == 64 && s.All(Uri.IsHexDigit) ? s.ToLowerInvariant() : null;
    }
}
