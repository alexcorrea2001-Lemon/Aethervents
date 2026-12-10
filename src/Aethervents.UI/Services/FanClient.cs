using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;

namespace Aethervents.UI.Services;

/// <summary>Resultado de una orden: el estado nuevo, o el mensaje de error del servicio.</summary>
public sealed record FanResult(FanStatus? Status, string? Error);

/// <summary>Órdenes de ventiladores al servicio.</summary>
public static class FanClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    public static async Task<FanStatus?> GetStatusAsync() =>
        (await SendAsync(IpcMessageTypes.FansStatus, null)).Status;

    public static Task<FanResult> SetAsync(string controlId, FanMode mode, float? duty = null) =>
        SendAsync(IpcMessageTypes.FansSet,
            IpcPayload.From(new FanSetRequest(controlId, mode, duty), AetherventsJson.Default.FanSetRequest));

    public static Task<FanResult> IdentifyAsync(string controlId) =>
        SendAsync(IpcMessageTypes.FansIdentify,
            IpcPayload.From(new FanIdentifyRequest(controlId), AetherventsJson.Default.FanIdentifyRequest));

    public static Task<FanResult> SetPresetAsync(FanPreset preset) =>
        SendAsync(IpcMessageTypes.FansPreset,
            IpcPayload.From(new FanPresetRequest(preset), AetherventsJson.Default.FanPresetRequest));

    public static Task<FanResult> ReleaseAllAsync() => SendAsync(IpcMessageTypes.FansRelease, null);

    private static async Task<FanResult> SendAsync(string type, JsonElement? payload)
    {
        try
        {
            var response = await IpcClient.SendAsync(type, payload, Timeout);
            return response.Ok
                ? new FanResult(IpcPayload.Read(response.Payload, AetherventsJson.Default.FanStatus), null)
                : new FanResult(null, response.Error ?? "El servicio rechazó la orden.");
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return new FanResult(null, "El servicio de Aethervents no responde.");
        }
    }
}
