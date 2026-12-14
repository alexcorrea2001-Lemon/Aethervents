using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Profiles;

namespace Aethervents.UI.Services;

/// <summary>Resultado de una orden de perfiles: el estado nuevo, o el error.</summary>
public sealed record ProfileResult(ProfileStatus? Status, string? Error);

/// <summary>Órdenes de perfiles y reglas por juego al servicio.</summary>
public static class ProfilesClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static async Task<ProfileStatus?> GetStatusAsync() =>
        (await SendAsync(IpcMessageTypes.ProfilesStatus, null)).Status;

    public static Task<ProfileResult> ApplyAsync(string id) =>
        SendAsync(IpcMessageTypes.ProfilesApply, IpcPayload.From(new ProfileApplyRequest(id), AetherventsJson.Default.ProfileApplyRequest));

    public static Task<ProfileResult> SaveAsync(ProfileSaveRequest request) =>
        SendAsync(IpcMessageTypes.ProfilesSave, IpcPayload.From(request, AetherventsJson.Default.ProfileSaveRequest));

    public static Task<ProfileResult> DeleteAsync(string id) =>
        SendAsync(IpcMessageTypes.ProfilesDelete, IpcPayload.From(new ProfileDeleteRequest(id), AetherventsJson.Default.ProfileDeleteRequest));

    public static Task<ProfileResult> SetRulesAsync(GameRule[] rules) =>
        SendAsync(IpcMessageTypes.ProfilesRules, IpcPayload.From(new ProfileRulesSetRequest(rules), AetherventsJson.Default.ProfileRulesSetRequest));

    public static Task<ProfileResult> SetTemperatureRulesAsync(TemperatureRule[] rules) =>
        SendAsync(IpcMessageTypes.ProfilesTemp, IpcPayload.From(new ProfileTempRulesSetRequest(rules), AetherventsJson.Default.ProfileTempRulesSetRequest));

    /// <summary>«Ventiladores: Silencio · Luces: Arcoíris».</summary>
    public static string Summary(Profile profile, FanCurveDef[]? curves)
    {
        string fans = profile.Fans is null ? "no cambia"
            : profile.Fans.CurveId is not { } id ? "BIOS"
            : curves?.FirstOrDefault(c => c.Id == id)?.Name ?? "curva guardada";

        string lights;
        if (profile.Lighting is not { } l)
            lights = "no cambia";
        else if (!l.Enabled)
            lights = "sin controlar";
        else
        {
            var modes = l.Custom.Values.Where(e => e is not null).Select(e => e.Mode).Distinct().ToArray();
            if (modes.Length == 0)
                modes = [l.Mode];
            lights = modes.Length == 1 ? LightingEffects.ModeName(modes[0]) : "varios modos";
        }
        return $"Ventiladores: {fans} · Luces: {lights}";
    }

    private static async Task<ProfileResult> SendAsync(string type, JsonElement? payload)
    {
        try
        {
            var response = await IpcClient.SendAsync(type, payload, Timeout);
            return response.Ok
                ? new ProfileResult(IpcPayload.Read(response.Payload, AetherventsJson.Default.ProfileStatus), null)
                : new ProfileResult(null, response.Error ?? "El servicio rechazó la orden.");
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return new ProfileResult(null, "El servicio de Aethervents no responde.");
        }
    }
}
