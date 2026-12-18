using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Aethervents.Core.Json;

namespace Aethervents.Core.Ipc;

public delegate Task<JsonElement?> IpcHandler(JsonElement? payload, CancellationToken cancellationToken);

/// <summary>
/// Recibe el texto de una solicitud, llama al manejador de su tipo y devuelve el texto de la respuesta.
/// Nunca lanza: cualquier fallo se convierte en una respuesta de error sin detalles internos.
/// </summary>
public sealed class IpcDispatcher
{
    private readonly Dictionary<string, IpcHandler> _handlers = new(StringComparer.Ordinal);

    public void Register(string type, IpcHandler handler) => _handlers[type] = handler;

    /// <param name="callerIsAdmin">Si quien pide la orden es administrador. Por defecto no, para que olvidarlo no abra nada.</param>
    public async Task<string> HandleAsync(string requestJson, CancellationToken cancellationToken = default, bool callerIsAdmin = false)
    {
        IpcRequest? request;
        try
        {
            request = JsonSerializer.Deserialize(requestJson, AetherventsJson.Default.IpcRequest);
        }
        catch (JsonException)
        {
            return Serialize(new IpcResponse(0, false, "Solicitud mal formada."));
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Type))
            return Serialize(new IpcResponse(request?.Id ?? 0, false, "Solicitud mal formada."));

        if (!_handlers.TryGetValue(request.Type, out var handler))
            return Serialize(new IpcResponse(request.Id, false, $"Tipo de solicitud desconocido: {request.Type}."));

        if (IpcPermissions.RequiresAdmin(request.Type) && !callerIsAdmin)
            return Serialize(new IpcResponse(request.Id, false, IpcErrors.AdminRequired));

        try
        {
            var payload = await handler(request.Payload, cancellationToken).ConfigureAwait(false);
            return Serialize(new IpcResponse(request.Id, true, null, payload));
        }
        catch (IpcValidationException ex)
        {
            return Serialize(new IpcResponse(request.Id, false, ex.Message));
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Serialize(new IpcResponse(request.Id, false, "Error interno del servicio."));
        }
    }

    private static string Serialize(IpcResponse response) =>
        JsonSerializer.Serialize(response, AetherventsJson.Default.IpcResponse);
}

/// <summary>Conversión entre objetos y la carga útil JSON de los mensajes.</summary>
public static class IpcPayload
{
    public static JsonElement From<T>(T value, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.SerializeToElement(value, typeInfo);

    public static T Read<T>(JsonElement? payload, JsonTypeInfo<T> typeInfo)
    {
        if (payload is null || payload.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            throw new IpcValidationException("Falta la carga útil de la solicitud.");
        try
        {
            return JsonSerializer.Deserialize(payload.Value, typeInfo)
                   ?? throw new IpcValidationException("Carga útil vacía.");
        }
        catch (JsonException)
        {
            throw new IpcValidationException("Carga útil con formato incorrecto.");
        }
    }
}
