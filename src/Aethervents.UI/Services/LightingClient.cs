using System.Diagnostics;
using System.Text.Json;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.Services;

/// <summary>Resultado de una orden de iluminación: el estado nuevo, o el error.</summary>
public sealed record LightingResult(LightingStatus? Status, string? Error);

/// <summary>Órdenes de iluminación al servicio.</summary>
public static class LightingClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static async Task<LightingStatus?> GetStatusAsync() =>
        (await SendAsync(IpcMessageTypes.LightingStatus, null)).Status;

    public static Task<LightingResult> SetAsync(LightingSettings settings) =>
        SendAsync(IpcMessageTypes.LightingSet,
            IpcPayload.From(new LightingSetRequest(settings), AetherventsJson.Default.LightingSetRequest));

    public static Task<LightingResult> RescanAsync() => SendAsync(IpcMessageTypes.LightingRescan, null);

    private static async Task<LightingResult> SendAsync(string type, JsonElement? payload)
    {
        try
        {
            var response = await IpcClient.SendAsync(type, payload, Timeout);
            return response.Ok
                ? new LightingResult(IpcPayload.Read(response.Payload, AetherventsJson.Default.LightingStatus), null)
                : new LightingResult(null, response.Error ?? "El servicio rechazó la orden.");
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return new LightingResult(null, "El servicio de Aethervents no responde.");
        }
    }
}

/// <summary>
/// Abre OpenRGB (minimizado y con su servidor) cuando la iluminación está activa y no responde.
/// Lo abre la app, con el usuario, y no el servicio. Cada cuánto se intenta: <see cref="OpenRgbKeeper"/>.
/// </summary>
public static class OpenRgbLauncher
{
    private static readonly OpenRgbKeeper Keeper = new();
    private static readonly System.Windows.Threading.DispatcherTimer Watch = new() { Interval = TimeSpan.FromSeconds(30) };

    /// <summary>H3: vigila desde la bandeja que OpenRGB siga abierto, y si se cierra lo vuelve a abrir oculto.</summary>
    public static void StartWatching()
    {
        if (Watch.IsEnabled)
            return;
        Watch.Tick += async (_, _) => EnsureRunning(await LightingClient.GetStatusAsync());
        Watch.Start();
    }

    public static void StopWatching() => Watch.Stop();

    /// <summary>El OpenRGB que se abriría: el que usa el usuario o, si no hay, el que trae el instalador.</summary>
    public static string? FindPath() =>
        OpenRgbLocator.Choose(App.UiSettings.OpenRgbPath, OpenRgbLocator.Bundled(AppContext.BaseDirectory), File.Exists);

    public static bool IsRunning()
    {
        var processes = Process.GetProcessesByName("OpenRGB");
        foreach (var process in processes)
            process.Dispose();
        return processes.Length > 0;
    }

    /// <summary>Si hace falta y se puede, lo abre. Devuelve true si lo ha intentado.</summary>
    public static bool EnsureRunning(LightingStatus? status)
    {
        RememberPath();
        string? path = FindPath();
        if (status is not { Settings.Enabled: true } || path is null)
            return false;
        // Abierto pero sin conexión (aún está arrancando, o sin su servidor): no se abre otro.
        if (!status.Connected && IsRunning())
            return false;
        return Keeper.ShouldOpen(status.Connected, DateTimeOffset.UtcNow) && Launch(path);
    }

    /// <summary>
    /// Sin ruta guardada, la aprende de OpenRGB cuando el usuario lo tiene abierto: así Aethervents puede abrirlo
    /// después sin que haya que indicarle dónde está.
    /// </summary>
    private static void RememberPath()
    {
        if (!string.IsNullOrEmpty(App.UiSettings.OpenRgbPath) && File.Exists(App.UiSettings.OpenRgbPath))
            return;
        try
        {
            foreach (var process in Process.GetProcessesByName("OpenRGB"))
            {
                using (process)
                {
                    if (process.MainModule?.FileName is { } path && File.Exists(path))
                    {
                        App.UiSettings.OpenRgbPath = path;
                        App.UiStore.Save(App.UiSettings);
                        return;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException
                                       or UnauthorizedAccessException or NotSupportedException)
        {
            // Sin permiso para leer el programa (por ejemplo, abierto como administrador): se queda sin ruta.
        }
    }

    /// <summary>
    /// Abre OpenRGB. Por defecto oculto, sin ventana ni icono en la bandeja (solo su servidor para las luces).
    /// Con <paramref name="visible"/>, con su ventana, para cuando el usuario quiere configurarlo.
    /// </summary>
    public static bool Launch(string path, bool visible = false)
    {
        try
        {
            string args = OpenRgbLocator.Arguments(visible, alreadyRunning: visible && IsRunning());
            Process.Start(new ProcessStartInfo(path, args)
            {
                UseShellExecute = false,
                CreateNoWindow = !visible,
                WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
