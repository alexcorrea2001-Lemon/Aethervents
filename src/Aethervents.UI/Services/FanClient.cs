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

    public static Task<FanResult> SetAsync(string controlId, FanMode mode, float? duty = null, string? curveId = null) =>
        SendAsync(IpcMessageTypes.FansSet,
            IpcPayload.From(new FanSetRequest(controlId, mode, duty, curveId), AetherventsJson.Default.FanSetRequest));

    public static Task<FanResult> UnlockPumpAsync(string controlId) =>
        SendAsync(IpcMessageTypes.FansUnlockPump,
            IpcPayload.From(new FanUnlockPumpRequest(controlId), AetherventsJson.Default.FanUnlockPumpRequest));

    public static Task<FanResult> IdentifyAsync(string controlId) =>
        SendAsync(IpcMessageTypes.FansIdentify,
            IpcPayload.From(new FanIdentifyRequest(controlId), AetherventsJson.Default.FanIdentifyRequest));

    /// <summary>Modo general: la curva que siguen los ventiladores en Auto, o null para BIOS.</summary>
    public static Task<FanResult> SetActiveCurveAsync(string? curveId) =>
        SendAsync(IpcMessageTypes.FansActive,
            IpcPayload.From(new FanActiveCurveRequest(curveId), AetherventsJson.Default.FanActiveCurveRequest));

    public static Task<FanResult> JoinAsync(string memberId, string? leaderId) =>
        SendAsync(IpcMessageTypes.FansJoin,
            IpcPayload.From(new FanJoinRequest(memberId, leaderId), AetherventsJson.Default.FanJoinRequest));

    /// <summary>Crea (sin id) o cambia una curva propia.</summary>
    public static Task<FanResult> SaveCurveAsync(FanCurveDef curve) =>
        SendAsync(IpcMessageTypes.FansCurveSave,
            IpcPayload.From(new FanCurveSaveRequest(curve), AetherventsJson.Default.FanCurveSaveRequest));

    public static Task<FanResult> DeleteCurveAsync(string id) =>
        SendAsync(IpcMessageTypes.FansCurveDelete,
            IpcPayload.From(new FanCurveDeleteRequest(id), AetherventsJson.Default.FanCurveDeleteRequest));

    public static Task<FanResult> RestoreCurveAsync(string id) =>
        SendAsync(IpcMessageTypes.FansCurveRestore,
            IpcPayload.From(new FanCurveDeleteRequest(id), AetherventsJson.Default.FanCurveDeleteRequest));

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
        FanSlots.IsEmpty(leader, members);

    public static bool IsHidden(FanChannelInfo leader, IEnumerable<FanChannelInfo> members) =>
        !SensorPreferencesService.Instance.Current.IsVisible(Key(leader.ControlId), AutoHidden(leader, members));
}
