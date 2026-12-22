using Aethervents.Core.Alerts;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;

namespace Aethervents.UI.Services;

/// <summary>Pregunta ligera al servicio para los avisos y el icono de la bandeja.</summary>
public static class WatchClient
{
    /// <returns>Si el servicio responde, y su estado.</returns>
    public static async Task<(bool Up, WatchStatus? Status)> GetAsync()
    {
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.WatchGet, null, TimeSpan.FromSeconds(2));
            // Un servicio de una versión anterior no la conoce, pero está en marcha.
            return (true, response.Ok ? IpcPayload.Read(response.Payload, AetherventsJson.Default.WatchStatus) : new WatchStatus(null, null, []));
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return (false, null);
        }
    }
}
