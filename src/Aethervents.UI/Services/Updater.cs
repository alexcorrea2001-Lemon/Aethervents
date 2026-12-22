using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Aethervents.Core.Updates;

namespace Aethervents.UI.Services;

/// <summary>
/// «Buscar actualizaciones»: pregunta a GitHub por la última versión, descarga su instalador y lo ejecuta.
/// Solo se conecta cuando el usuario pulsa el botón.
/// </summary>
public static class Updater
{
    private const string FolderPrefix = "Aethervents-actualizacion-";
    /// <summary>Sin recibir nada durante este tiempo, la descarga se da por perdida.</summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Aethervents");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>La última versión publicada, o null con el motivo en <paramref name="error"/>.</summary>
    public static async Task<(ReleaseInfo? Release, string? Error)> GetLatestAsync()
    {
        try
        {
            using var response = await Http.GetAsync(UpdateCheck.LatestReleaseApi);
            if (!response.IsSuccessStatusCode)
                return (null, $"GitHub no respondió bien ({(int)response.StatusCode}). Prueba más tarde.");
            var release = UpdateCheck.ParseRelease(await response.Content.ReadAsStringAsync());
            return release is null ? (null, "La última versión de GitHub no trae instalador.") : (release, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, "No se pudo conectar con GitHub. Comprueba la conexión a internet.");
        }
    }

    /// <summary>
    /// Descarga el instalador, comprueba que su huella SHA-256 es la publicada y lo lanza en modo silencioso.
    /// Devuelve el error, o null si arrancó. Sin huella, o si no coincide, no se instala nada.
    /// </summary>
    public static async Task<string?> DownloadAndRunAsync(ReleaseInfo release, IProgress<int>? progress = null)
    {
        if (!UpdateCheck.IsTrustedDownload(release.SetupUrl))
            return "La descarga no viene de GitHub: no se instala.";

        // Carpeta nueva con nombre al azar: nadie puede dejar ahí un archivo preparado de antemano.
        string folder = Path.Combine(Path.GetTempPath(), FolderPrefix + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, Path.GetFileName(release.SetupName));
        try
        {
            string? expected = release.Sha256 ?? await DownloadHashAsync(release);
            if (expected is null)
                return "Esta versión no trae huella de comprobación, así que no se instala sola. Descárgala desde la página de GitHub.";

            DeleteOldDownloads();
            Directory.CreateDirectory(folder);
            using (var response = await Http.GetAsync(release.SetupUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long? total = response.Content.Headers.ContentLength;
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var target = File.Create(path);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                // El límite de HttpClient solo cubre la cabecera: sin este, una descarga cortada se quedaba esperando siempre.
                using var stall = new CancellationTokenSource(StallTimeout);
                while ((read = await source.ReadAsync(buffer, stall.Token)) > 0)
                {
                    stall.CancelAfter(StallTimeout);
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total is > 0)
                        progress?.Report((int)(done * 100 / total.Value));
                }
            }

            // Se abre en solo lectura y sin dejar escribir a nadie más hasta que el instalador ha arrancado:
            // así el archivo que se ejecuta es el mismo cuya huella se acaba de comprobar.
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (!UpdateCheck.MatchesSha256(locked, expected))
                {
                    locked.Dispose();
                    TryDelete(folder);
                    return "El archivo descargado no coincide con el publicado, así que no se instala. Prueba más tarde.";
                }

                // Silencioso: solo se ve la barra de progreso; al terminar vuelve a abrir Aethervents.
                Process.Start(new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
            }
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
                                       or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            TryDelete(folder);
            return ex is System.ComponentModel.Win32Exception
                ? "Cancelado: hace falta aceptar el permiso de administrador."
                : "No se pudo descargar el instalador. Prueba más tarde.";
        }
    }

    /// <summary>La huella del archivo «.sha256» publicado junto al instalador, o null si no hay o no es válida.</summary>
    private static async Task<string?> DownloadHashAsync(ReleaseInfo release)
    {
        if (release.Sha256Url is not { } url || !UpdateCheck.IsTrustedDownload(url))
            return null;
        using var response = await Http.GetAsync(url);
        if (!response.IsSuccessStatusCode)
            return null;
        return UpdateCheck.ParseHashFile(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Los instaladores de actualizaciones anteriores (unos 23 MB cada uno) que quedaron en la carpeta temporal.</summary>
    private static void DeleteOldDownloads()
    {
        try
        {
            foreach (var old in Directory.GetDirectories(Path.GetTempPath(), FolderPrefix + "*"))
                TryDelete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Solo es limpieza.
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Es una carpeta temporal: si no se puede borrar ahora, Windows la limpiará.
        }
    }
}
