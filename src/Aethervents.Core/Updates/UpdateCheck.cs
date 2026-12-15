using System.Text.Json;

namespace Aethervents.Core.Updates;

/// <summary>La última versión publicada en GitHub y su instalador.</summary>
public sealed record ReleaseInfo(string Tag, string PageUrl, string SetupName, string SetupUrl);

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
            foreach (var asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                string? url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (name is not null && url is not null
                    && name.StartsWith("Aethervents-Setup", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return new ReleaseInfo(tagName, page, name, url);
            }
            return null;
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
}
