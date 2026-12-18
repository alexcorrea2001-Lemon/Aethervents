using System.Net.Sockets;
using Aethervents.Core.Lighting;

namespace Aethervents.Service;

/// <summary>
/// Cliente del servidor SDK de OpenRGB (TCP local). Un solo hilo lo usa: el de <see cref="LightingController"/>.
/// Las órdenes de color no tienen respuesta; solo se leen respuestas al pedir la lista de dispositivos.
/// </summary>
public sealed class OpenRgbClient : IDisposable
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(2);

    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;

    private OpenRgbClient(TcpClient tcp)
    {
        _tcp = tcp;
        _stream = tcp.GetStream();
    }

    /// <summary>Versión del protocolo negociada con el servidor.</summary>
    public uint Version { get; private set; }

    /// <summary>El servidor avisó de que cambió la lista de dispositivos.</summary>
    public bool DeviceListChanged { get; set; }

    public static async Task<OpenRgbClient> ConnectAsync(int port, CancellationToken ct)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(1));
            await tcp.ConnectAsync("127.0.0.1", port, timeout.Token);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }

        var client = new OpenRgbClient(tcp);
        try
        {
            await client.WriteAsync(OpenRgbProtocol.ProtocolVersionRequest(), ct);
            var reply = await client.ReadAsync(OpenRgbProtocol.RequestProtocolVersion, ct, allowTimeout: true);
            // Sin respuesta: servidor antiguo (versión 0).
            client.Version = reply is null ? 0 : Math.Min(OpenRgbProtocol.ReadUInt32(reply), OpenRgbProtocol.ClientVersion);
            await client.WriteAsync(OpenRgbProtocol.ClientNameRequest("Aethervents"), ct);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public async Task<OpenRgbDevice[]> GetDevicesAsync(CancellationToken ct)
    {
        DeviceListChanged = false;
        await WriteAsync(OpenRgbProtocol.ControllerCountRequest(), ct);
        var countReply = await ReadAsync(OpenRgbProtocol.RequestControllerCount, ct)
                         ?? throw new IOException("OpenRGB no respondió.");
        int count = (int)Math.Min(OpenRgbProtocol.ReadUInt32(countReply), 64);

        var devices = new List<OpenRgbDevice>(count);
        for (int i = 0; i < count; i++)
        {
            await WriteAsync(OpenRgbProtocol.ControllerDataRequest((uint)i, Version), ct);
            var data = await ReadAsync(OpenRgbProtocol.RequestControllerData, ct)
                       ?? throw new IOException("OpenRGB no respondió.");
            devices.Add(OpenRgbProtocol.ParseController(i, data, Version));
        }
        return [.. devices];
    }

    /// <summary>Perfiles guardados en OpenRGB. Vacío si el servidor es antiguo o no contesta.</summary>
    public async Task<string[]> GetProfilesAsync(CancellationToken ct)
    {
        if (Version < OpenRgbProtocol.ProfilesMinVersion)
            return [];
        await WriteAsync(OpenRgbProtocol.ProfileListRequest(), ct);
        var reply = await ReadAsync(OpenRgbProtocol.RequestProfileList, ct, allowTimeout: true);
        if (reply is null)
            return [];
        try
        {
            return OpenRgbProtocol.ParseProfileList(reply);
        }
        catch (FormatException)
        {
            return [];
        }
    }

    /// <summary>Pide a OpenRGB que cargue un perfil suyo (la orden no tiene respuesta).</summary>
    public Task LoadProfileAsync(string name, CancellationToken ct) =>
        WriteAsync(OpenRgbProtocol.LoadProfileRequest(name), ct);

    /// <summary>Cambia el dispositivo a un modo suyo. En los modos «por LED» manda después el color a todos los LED.</summary>
    public async Task SetModeAsync(OpenRgbDevice device, int modeIndex, HardwareSetting setting, CancellationToken ct)
    {
        await WriteAsync(OpenRgbProtocol.UpdateModeRequest((uint)device.Index, modeIndex, setting.Mode, Version), ct);
        if (setting.LedColor is { } color)
            await WriteAsync(OpenRgbProtocol.UpdateLedsRequest((uint)device.Index, device.LedCount, color), ct);
    }

    /// <summary>Pone el dispositivo en su modo de colores directos (para poder mandarle colores).</summary>
    public Task SetCustomModeAsync(int index, CancellationToken ct) =>
        WriteAsync(OpenRgbProtocol.CustomModeRequest((uint)index), ct);

    public Task SetColorAsync(OpenRgbDevice device, RgbColor color, CancellationToken ct) =>
        WriteAsync(OpenRgbProtocol.UpdateLedsRequest((uint)device.Index, device.LedCount, color), ct);

    /// <summary>I5: un color por LED (zonas con su propio color), en un solo paquete para que no parpadee.</summary>
    public Task SetLedsAsync(OpenRgbDevice device, IReadOnlyList<RgbColor> colors, CancellationToken ct) =>
        WriteAsync(OpenRgbProtocol.UpdateLedsRequest((uint)device.Index, colors), ct);

    /// <summary>Lee los avisos pendientes del servidor (sin esperar) para no dejarlos acumulados.</summary>
    public async Task DrainAsync(CancellationToken ct)
    {
        while (_stream.DataAvailable)
            _ = await ReadAsync(uint.MaxValue, ct, allowTimeout: true);
    }

    private async Task WriteAsync(byte[] packet, CancellationToken ct)
    {
        await _stream.WriteAsync(packet, ct);
        await _stream.FlushAsync(ct);
    }

    /// <summary>
    /// Lee paquetes hasta el del tipo esperado y devuelve sus datos. Los avisos de cambio de lista se anotan.
    /// Con <paramref name="allowTimeout"/>, sin respuesta a tiempo devuelve null en lugar de fallar.
    /// </summary>
    private async Task<byte[]?> ReadAsync(uint expectedId, CancellationToken ct, bool allowTimeout = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReplyTimeout);
        try
        {
            var header = new byte[OpenRgbProtocol.HeaderSize];
            while (true)
            {
                await _stream.ReadExactlyAsync(header, timeout.Token);
                var (_, id, size) = OpenRgbProtocol.ReadHeader(header);
                var payload = new byte[size];
                if (size > 0)
                    await _stream.ReadExactlyAsync(payload, timeout.Token);
                if (id == OpenRgbProtocol.DeviceListUpdated)
                    DeviceListChanged = true;
                if (id == expectedId || expectedId == uint.MaxValue)
                    return payload;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            if (allowTimeout)
                return null;
            throw new IOException("OpenRGB no respondió a tiempo.");
        }
    }

    public void Dispose()
    {
        _stream.Dispose();
        _tcp.Dispose();
    }
}
