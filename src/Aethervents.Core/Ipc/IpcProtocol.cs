using System.Text.Json;

namespace Aethervents.Core.Ipc;

/// <summary>
/// Protocolo entre la interfaz y el servicio: un mensaje JSON por línea, codificado en UTF-8,
/// sobre una canalización con nombre (Named Pipe) local.
/// </summary>
public static class IpcProtocol
{
    /// <summary>Nombre de la canalización. La versión permite cambiar el protocolo sin romper instalaciones.</summary>
    public const string PipeName = "Aethervents.Service.v1";

    /// <summary>Tamaño máximo de un mensaje. Protege al servicio de mensajes desmesurados.</summary>
    public const int MaxMessageBytes = 64 * 1024;
}

public static class IpcMessageTypes
{
    public const string Ping = "ping";
    public const string Status = "status";
    public const string SettingsGet = "settings.get";
    public const string SettingsSet = "settings.set";
}

public sealed record IpcRequest(int Id, string Type, JsonElement? Payload = null);

public sealed record IpcResponse(int Id, bool Ok, string? Error = null, JsonElement? Payload = null);

/// <summary>Estado del servicio que se muestra en la interfaz.</summary>
public sealed record ServiceStatus(string Version, DateTimeOffset StartedAtUtc, bool HardwareReady);

/// <summary>Error de comunicación o de formato en el canal IPC.</summary>
public class IpcException(string message) : Exception(message);

/// <summary>Solicitud con datos inválidos. Su mensaje se devuelve tal cual al cliente.</summary>
public sealed class IpcValidationException(string message) : IpcException(message);
