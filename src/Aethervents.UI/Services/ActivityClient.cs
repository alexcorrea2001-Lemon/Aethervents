using Aethervents.Core.Diagnostics;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;

namespace Aethervents.UI.Services;

/// <summary>Pide al servicio la lista «Actividad» (D3).</summary>
public static class ActivityClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(4);

    /// <summary>La actividad, o null si el servicio no responde.</summary>
    public static async Task<ActivityLog?> GetAsync()
    {
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.ActivityGet, null, Timeout);
            return response.Ok ? IpcPayload.Read(response.Payload, AetherventsJson.Default.ActivityLog) : null;
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return null;
        }
    }
}
