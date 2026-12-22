using System.Text.Json;
using Aethervents.Core.Backup;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.Service;

/// <summary>Registra las solicitudes que entiende el servicio.</summary>
public static class IpcHandlers
{
    public static IpcDispatcher Create(ServiceState state)
    {
        var dispatcher = new IpcDispatcher();

        dispatcher.Register(IpcMessageTypes.Ping,
            (_, _) => Task.FromResult<JsonElement?>(null));

        dispatcher.Register(IpcMessageTypes.Status,
            (_, _) => Task.FromResult<JsonElement?>(
                IpcPayload.From(state.GetStatus(), AetherventsJson.Default.ServiceStatus)));

        dispatcher.Register(IpcMessageTypes.SettingsGet,
            (_, _) => Task.FromResult<JsonElement?>(
                IpcPayload.From(state.GetSettings(), AetherventsJson.Default.ServiceSettings)));

        dispatcher.Register(IpcMessageTypes.SettingsSet, (payload, _) =>
        {
            var incoming = IpcPayload.Read(payload, AetherventsJson.Default.ServiceSettings);
            var applied = state.UpdateSettings(incoming);
            return Task.FromResult<JsonElement?>(
                IpcPayload.From(applied, AetherventsJson.Default.ServiceSettings));
        });

        dispatcher.Register(IpcMessageTypes.SensorsGet, (_, _) =>
        {
            var snapshot = state.GetSnapshot()
                           ?? throw new IpcValidationException("Los sensores todavía no están listos.");
            return Task.FromResult<JsonElement?>(
                IpcPayload.From(snapshot, AetherventsJson.Default.SensorSnapshot));
        });

        dispatcher.Register(IpcMessageTypes.SensorsHistory, (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.SensorHistoryRequest);
            if (request.SensorIds is null || request.SensorIds.Length == 0)
                throw new IpcValidationException("Indica al menos un sensor.");
            return Task.FromResult<JsonElement?>(
                IpcPayload.From(state.GetHistory(request), AetherventsJson.Default.SensorHistory));
        });

        dispatcher.Register(IpcMessageTypes.FansStatus, (_, _) =>
            Task.FromResult<JsonElement?>(IpcPayload.From(state.GetFanStatus(), AetherventsJson.Default.FanStatus)));

        dispatcher.Register(IpcMessageTypes.FansSet, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanSetRequest);
            if (string.IsNullOrEmpty(request.ControlId) || !Enum.IsDefined(request.Mode))
                throw new IpcValidationException("Orden de ventilador no válida.");
            if (request.Duty is { } duty && (float.IsNaN(duty) || duty < 0 || duty > 100))
                throw new IpcValidationException("El porcentaje debe estar entre 0 y 100.");
            return await RunFanCommandAsync(state, fans => fans.SetMode(request));
        });

        dispatcher.Register(IpcMessageTypes.FansUnlockPump, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanUnlockPumpRequest);
            if (string.IsNullOrEmpty(request.ControlId))
                throw new IpcValidationException("Indica el ventilador.");
            return await RunFanCommandAsync(state, fans => fans.UnlockPump(request));
        });

        dispatcher.Register(IpcMessageTypes.FansIdentify, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanIdentifyRequest);
            if (string.IsNullOrEmpty(request.ControlId))
                throw new IpcValidationException("Indica el ventilador.");
            return await RunFanCommandAsync(state, fans => fans.Identify(request));
        });

        dispatcher.Register(IpcMessageTypes.FansActive, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanActiveCurveRequest);
            return await RunFanCommandAsync(state, fans => fans.SetActiveCurve(request));
        });

        dispatcher.Register(IpcMessageTypes.FansJoin, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanJoinRequest);
            if (string.IsNullOrEmpty(request.MemberId))
                throw new IpcValidationException("Indica el ventilador.");
            return await RunFanCommandAsync(state, fans => fans.Join(request));
        });

        dispatcher.Register(IpcMessageTypes.FansCurveSave, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanCurveSaveRequest);
            if (request.Curve is null)
                throw new IpcValidationException("Falta la curva.");
            return await RunFanCommandAsync(state, fans => fans.SaveCurve(request, out string? _));
        });

        dispatcher.Register(IpcMessageTypes.FansCurveDelete, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanCurveDeleteRequest);
            if (string.IsNullOrEmpty(request.Id))
                throw new IpcValidationException("Indica la curva.");
            return await RunFanCommandAsync(state, fans => fans.DeleteCurve(request));
        });

        dispatcher.Register(IpcMessageTypes.FansCurveRestore, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanCurveDeleteRequest);
            return await RunFanCommandAsync(state, fans => fans.RestoreCurve(request));
        });

        dispatcher.Register(IpcMessageTypes.FansRelease, async (_, _) =>
            await RunFanCommandAsync(state, fans =>
            {
                fans.ReleaseAll();
                return null;
            }));

        dispatcher.Register(IpcMessageTypes.ActivityGet, (_, _) =>
            Task.FromResult<JsonElement?>(IpcPayload.From(state.GetActivity(), AetherventsJson.Default.ActivityLog)));

        dispatcher.Register(IpcMessageTypes.WatchGet, (_, _) =>
            Task.FromResult<JsonElement?>(IpcPayload.From(state.GetWatch(), AetherventsJson.Default.WatchStatus)));

        dispatcher.Register(IpcMessageTypes.BackupGet, async (_, _) =>
        {
            FanServiceData? fans = null;
            if (state.GetFanStatus().Available)
                await RunFanCommandAsync(state, controller =>
                {
                    fans = controller.GetBackup();
                    return null;
                });
            return IpcPayload.From(new ServiceBackup(state.GetSettings(), fans, state.GetLightingSettings()), AetherventsJson.Default.ServiceBackup);
        });

        dispatcher.Register(IpcMessageTypes.BackupSet, async (payload, _) =>
        {
            var backup = IpcPayload.Read(payload, AetherventsJson.Default.ServiceBackup);
            // Primero los ventiladores: es lo único que puede fallar, y así no queda a medias.
            if (backup.Fans is { } fans)
            {
                fans.Normalize();
                await RunFanCommandAsync(state, controller =>
                {
                    controller.RestoreBackup(fans);
                    return null;
                });
            }
            if (backup.Lighting is { } lighting)
                state.UpdateLightingSettings(lighting);
            if (backup.Settings is { } settings)
                state.UpdateSettings(settings);
            return null;
        });

        dispatcher.Register(IpcMessageTypes.LightingStatus, (_, _) =>
            Task.FromResult<JsonElement?>(IpcPayload.From(state.GetLightingStatus(), AetherventsJson.Default.LightingStatus)));

        dispatcher.Register(IpcMessageTypes.LightingSet, (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.LightingSetRequest);
            if (request.Settings is null)
                throw new IpcValidationException("Faltan los ajustes de iluminación.");
            var applied = state.UpdateLightingSettings(request.Settings);
            // Se devuelven los ajustes aplicados con el último estado publicado.
            // El modo y si es propio de cada dispositivo salen de los ajustes nuevos, no del último paso del bucle.
            var last = state.GetLightingStatus();
            var devices = last.Devices.Select(d => d with
            {
                Custom = applied.IsCustom(d.Key),
                Mode = applied.EffectFor(d.Key).Mode,
            }).ToArray();
            var status = last with { Settings = applied, Devices = devices };
            return Task.FromResult<JsonElement?>(IpcPayload.From(status, AetherventsJson.Default.LightingStatus));
        });

        dispatcher.Register(IpcMessageTypes.LightingRescan, (_, _) =>
        {
            state.RequestLightingRescan();
            return Task.FromResult<JsonElement?>(IpcPayload.From(state.GetLightingStatus(), AetherventsJson.Default.LightingStatus));
        });

        return dispatcher;
    }

    /// <summary>Ejecuta la orden en el hilo del hardware y devuelve el estado nuevo de los ventiladores.</summary>
    private static async Task<JsonElement?> RunFanCommandAsync(ServiceState state, Func<FanController, string?> action)
    {
        if (!state.GetFanStatus().Available)
            throw new IpcValidationException(state.GetFanStatus().Note ?? "El control de ventiladores no está disponible.");

        var command = state.RunFanCommandAsync(action);
        if (await Task.WhenAny(command, Task.Delay(TimeSpan.FromSeconds(5))) != command)
            throw new IpcValidationException("El servicio no respondió a tiempo.");
        if (await command is { } error)
            throw new IpcValidationException(error);

        return IpcPayload.From(state.GetFanStatus(), AetherventsJson.Default.FanStatus);
    }
}
