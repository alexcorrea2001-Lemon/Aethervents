using System.Text.Json;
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

        return dispatcher;
    }
}
