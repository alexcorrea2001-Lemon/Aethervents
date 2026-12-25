using System.IO.Pipes;
using System.Text.Json;
using Aethervents.Core.Json;

namespace Aethervents.Core.Ipc;

/// <summary>Cliente del canal IPC. Abre una conexión por solicitud: sencillo y suficiente para la interfaz.</summary>
public static class IpcClient
{
    private static int s_nextId;

    /// <summary>Solo para las pruebas de pantalla: contesta en lugar del servicio.</summary>
    internal static Func<string, JsonElement?, IpcResponse>? Fake { get; set; }

    /// <summary>
    /// La app lo activa al arrancar: solo habla con un canal creado por SYSTEM o un administrador (ver
    /// <see cref="IpcServerTrust"/>). Las pruebas lo dejan apagado porque crean su propio canal.
    /// </summary>
    public static bool RequireTrustedServer { get; set; }

    /// <summary>
    /// El servicio solo puede comprobar quién es la app (para saber si es administrador), no actuar en su nombre.
    /// </summary>
    public static NamedPipeClientStream CreatePipe(string pipeName) =>
        new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);

    public static async Task<IpcResponse> SendAsync(
        string type, JsonElement? payload, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (Fake is { } fake)
            return fake(type, payload);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        await using var pipe = CreatePipe(IpcProtocol.PipeName);
        await pipe.ConnectAsync(cts.Token).ConfigureAwait(false);
        if (RequireTrustedServer && OperatingSystem.IsWindows() && !IpcServerTrust.IsTrustedOwner(IpcServerTrust.ReadOwner(pipe)))
            throw new IpcException("El canal «Aethervents» no lo ha creado el servicio: no se usa.");

        var channel = new IpcChannel(pipe);
        int id = Interlocked.Increment(ref s_nextId);
        var request = new IpcRequest(id, type, payload);
        await channel.WriteMessageAsync(
            JsonSerializer.Serialize(request, AetherventsJson.Default.IpcRequest), cts.Token).ConfigureAwait(false);

        var line = await channel.ReadMessageAsync(cts.Token).ConfigureAwait(false)
                   ?? throw new IpcException("El servicio cerró la conexión sin responder.");

        IpcResponse? response;
        try
        {
            response = JsonSerializer.Deserialize(line, AetherventsJson.Default.IpcResponse);
        }
        catch (JsonException)
        {
            throw new IpcException("Respuesta del servicio con formato incorrecto.");
        }

        if (response is null || response.Id != id)
            throw new IpcException("Respuesta inesperada del servicio.");
        return response;
    }
}
