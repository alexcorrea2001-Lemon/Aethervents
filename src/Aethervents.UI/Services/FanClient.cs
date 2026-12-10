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

    public static Task<FanResult> JoinAsync(string memberId, string? leaderId) =>
        SendAsync(IpcMessageTypes.FansJoin,
            IpcPayload.From(new FanJoinRequest(memberId, leaderId), AetherventsJson.Default.FanJoinRequest));

    public static Task<FanResult> SetCurveAsync(FanCurveTarget target, FanCurvePoint[] points, FanTempSource source) =>
        SendAsync(IpcMessageTypes.FansCurve,
            IpcPayload.From(new FanCurveRequest(target, points, source), AetherventsJson.Default.FanCurveRequest));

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

/// <summary>
/// Qué ventiladores se ocultan. Se ocultan solos los de la placa que no han girado desde que arrancó
/// el servicio (nada conectado); el usuario puede forzar mostrar u ocultar cualquiera.
/// Las mismas reglas valen en Ventiladores y en el Inicio.
/// </summary>
public static class FanVisibility
{
    public static string Key(string controlId) => "fan:" + controlId;

    public static bool AutoHidden(FanChannelInfo leader, IEnumerable<FanChannelInfo> members) =>
        !leader.IsGpu && !leader.EverSpun && leader.Rpm is null or 0f && members.All(m => !m.EverSpun);

    public static bool IsHidden(FanChannelInfo leader, IEnumerable<FanChannelInfo> members) =>
        !SensorPreferencesService.Instance.Current.IsVisible(Key(leader.ControlId), AutoHidden(leader, members));
}
