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

    /// <summary>Tamaño máximo de un mensaje. Protege al servicio de mensajes desmesurados y deja margen para la lista de sensores (~32 KB con 250).</summary>
    public const int MaxMessageBytes = 256 * 1024;
}

public static class IpcMessageTypes
{
    public const string Ping = "ping";
    public const string Status = "status";
    public const string SettingsGet = "settings.get";
    public const string SettingsSet = "settings.set";
    public const string SensorsGet = "sensors.get";
    public const string SensorsHistory = "sensors.history";
    public const string FansStatus = "fans.status";
    public const string FansSet = "fans.set";
    public const string FansIdentify = "fans.identify";
    public const string FansUnlockPump = "fans.unlockPump";
    public const string FansRelease = "fans.release";
    public const string FansActive = "fans.active";
    public const string FansJoin = "fans.join";
    public const string FansCurveSave = "fans.curve.save";
    public const string FansCurveDelete = "fans.curve.delete";
    /// <summary>Deshace el último borrado de una curva.</summary>
    public const string FansCurveRestore = "fans.curve.restore";
    public const string LightingStatus = "lighting.status";
    public const string LightingSet = "lighting.set";
    public const string LightingRescan = "lighting.rescan";
    public const string ActivityGet = "activity.get";
    /// <summary>Lo justo para los avisos y el icono de la bandeja.</summary>
    public const string WatchGet = "watch.get";
    public const string BackupGet = "backup.get";
    public const string BackupSet = "backup.set";
}

public sealed record IpcRequest(int Id, string Type, JsonElement? Payload = null);

public sealed record IpcResponse(int Id, bool Ok, string? Error = null, JsonElement? Payload = null);

/// <summary>Estado del servicio que se muestra en la interfaz.</summary>
/// <remarks><see cref="HardwareNote"/> explica, si hace falta, por qué faltan sensores (por ejemplo, sin PawnIO).</remarks>
/// <param name="MemoryMb">Memoria privada en uso del servicio (MB), o null si no se ha medido.</param>
/// <param name="CpuPercent">CPU del servicio en la última medida (% de todo el equipo).</param>
/// <param name="CoreHardwareSeconds">Lo que tardó en encontrar el procesador y la gráfica al arrancar.</param>
/// <param name="AllHardwareSeconds">Lo que tardó en encontrar todo (también placa, memoria y discos).</param>
public sealed record ServiceStatus(string Version, DateTimeOffset StartedAtUtc, bool HardwareReady, string? HardwareNote = null,
    double? MemoryMb = null, double? CpuPercent = null, double? CoreHardwareSeconds = null, double? AllHardwareSeconds = null);

/// <summary>Error de comunicación o de formato en el canal IPC.</summary>
public class IpcException(string message) : Exception(message);

/// <summary>Solicitud con datos inválidos. Su mensaje se devuelve tal cual al cliente.</summary>
public sealed class IpcValidationException(string message) : IpcException(message);
