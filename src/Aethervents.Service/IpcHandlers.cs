using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;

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

        dispatcher.Register(IpcMessageTypes.FansIdentify, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanIdentifyRequest);
            if (string.IsNullOrEmpty(request.ControlId))
                throw new IpcValidationException("Indica el ventilador.");
            return await RunFanCommandAsync(state, fans => fans.Identify(request));
        });

        dispatcher.Register(IpcMessageTypes.FansPreset, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanPresetRequest);
            if (!Enum.IsDefined(request.Preset))
                throw new IpcValidationException("Modo no válido.");
            return await RunFanCommandAsync(state, fans => fans.SetPreset(request));
        });

        dispatcher.Register(IpcMessageTypes.FansJoin, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanJoinRequest);
            if (string.IsNullOrEmpty(request.MemberId))
                throw new IpcValidationException("Indica el ventilador.");
            return await RunFanCommandAsync(state, fans => fans.Join(request));
        });

        dispatcher.Register(IpcMessageTypes.FansCurve, async (payload, _) =>
        {
            var request = IpcPayload.Read(payload, AetherventsJson.Default.FanCurveRequest);
            return await RunFanCommandAsync(state, fans => fans.SetCurve(request));
        });

        dispatcher.Register(IpcMessageTypes.FansRelease, async (_, _) =>
            await RunFanCommandAsync(state, fans =>
            {
                fans.ReleaseAll();
                return null;
            }));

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
