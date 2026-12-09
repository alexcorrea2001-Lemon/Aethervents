using System.IO.Pipes;
using System.Text.Json;
using Aethervents.Core.Json;

namespace Aethervents.Core.Ipc;

/// <summary>Cliente del canal IPC. Abre una conexión por solicitud: sencillo y suficiente para la interfaz.</summary>
public static class IpcClient
{
    private static int s_nextId;

    public static async Task<IpcResponse> SendAsync(
        string type, JsonElement? payload, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        await using var pipe = new NamedPipeClientStream(
            ".", IpcProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(cts.Token).ConfigureAwait(false);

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
