using System.Text;
using System.Text.Json;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

public sealed class IpcChannelTests
{
    [Fact]
    public async Task LeeVariosMensajesSeguidos()
    {
        using var stream = new MemoryStream();
        var writer = new IpcChannel(stream);
        await writer.WriteMessageAsync("{\"a\":1}");
        await writer.WriteMessageAsync("{\"b\":\"ñandú\"}");
        stream.Position = 0;

        var reader = new IpcChannel(stream);

        Assert.Equal("{\"a\":1}", await reader.ReadMessageAsync());
        Assert.Equal("{\"b\":\"ñandú\"}", await reader.ReadMessageAsync());
        Assert.Null(await reader.ReadMessageAsync());
    }

    [Fact]
    public async Task LeeMensajesMayoresQueElBufferInterno()
    {
        var big = "{\"x\":\"" + new string('a', 10_000) + "\"}";
        using var stream = new MemoryStream();
        await new IpcChannel(stream).WriteMessageAsync(big);
        stream.Position = 0;

        Assert.Equal(big, await new IpcChannel(stream).ReadMessageAsync());
    }

    [Fact]
    public async Task RechazaMensajesDemasiadoGrandesAlLeer()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 200) + "\n"));
        var reader = new IpcChannel(stream, maxMessageBytes: 100);

        await Assert.ThrowsAsync<IpcException>(() => reader.ReadMessageAsync());
    }

    [Fact]
    public async Task RechazaMensajesDemasiadoGrandesAlEscribir()
    {
        using var stream = new MemoryStream();
        var writer = new IpcChannel(stream, maxMessageBytes: 100);

        await Assert.ThrowsAsync<IpcException>(() => writer.WriteMessageAsync(new string('x', 200)));
    }

    [Fact]
    public async Task RechazaSaltosDeLineaDentroDelMensaje()
    {
        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<IpcException>(() => new IpcChannel(stream).WriteMessageAsync("a\nb"));
    }

    [Fact]
    public async Task ConexionCortadaAMitadDeMensaje_Lanza()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"incompleto\""));

        await Assert.ThrowsAsync<IpcException>(() => new IpcChannel(stream).ReadMessageAsync());
    }
}

public sealed class IpcDispatcherTests
{
    private static string Request(int id, string type, JsonElement? payload = null) =>
        JsonSerializer.Serialize(new IpcRequest(id, type, payload), AetherventsJson.Default.IpcRequest);

    private static IpcResponse Parse(string json) =>
        JsonSerializer.Deserialize(json, AetherventsJson.Default.IpcResponse)!;

    [Fact]
    public async Task LlamaAlManejadorYDevuelveSuCarga()
    {
        var dispatcher = new IpcDispatcher();
        dispatcher.Register("status", (_, _) => Task.FromResult<JsonElement?>(
            IpcPayload.From(new ServiceStatus("0.1.0", DateTimeOffset.UnixEpoch, false), AetherventsJson.Default.ServiceStatus)));

        var response = Parse(await dispatcher.HandleAsync(Request(7, "status")));

        Assert.True(response.Ok);
        Assert.Equal(7, response.Id);
        var status = IpcPayload.Read(response.Payload, AetherventsJson.Default.ServiceStatus);
        Assert.Equal("0.1.0", status.Version);
    }

    [Fact]
    public async Task TipoDesconocido_DevuelveError()
    {
        var response = Parse(await new IpcDispatcher().HandleAsync(Request(3, "borrar.todo")));

        Assert.False(response.Ok);
        Assert.Equal(3, response.Id);
        Assert.Contains("desconocido", response.Error);
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{}")]
    [InlineData("null")]
    public async Task SolicitudMalFormada_DevuelveError(string raw)
    {
        var response = Parse(await new IpcDispatcher().HandleAsync(raw));

        Assert.False(response.Ok);
    }

    [Fact]
    public async Task ErrorDeValidacion_DevuelveSuMensaje()
    {
        var dispatcher = new IpcDispatcher();
        dispatcher.Register("settings.set", (payload, _) =>
        {
            IpcPayload.Read(payload, AetherventsJson.Default.ServiceSettings);
            return Task.FromResult<JsonElement?>(null);
        });

        var response = Parse(await dispatcher.HandleAsync(Request(1, "settings.set")));

        Assert.False(response.Ok);
        Assert.Equal("Falta la carga útil de la solicitud.", response.Error);
    }

    [Fact]
    public async Task ErrorInterno_NoRevelaDetalles()
    {
        var dispatcher = new IpcDispatcher();
        dispatcher.Register("ping", (_, _) => throw new InvalidOperationException(@"C:\ruta\secreta"));

        var response = Parse(await dispatcher.HandleAsync(Request(1, "ping")));

        Assert.False(response.Ok);
        Assert.Equal("Error interno del servicio.", response.Error);
    }

    [Fact]
    public void LaCargaDeAjustesIdaYVuelta()
    {
        var element = IpcPayload.From(new ServiceSettings { SensorIntervalMs = 3000 }, AetherventsJson.Default.ServiceSettings);

        var back = IpcPayload.Read(element, AetherventsJson.Default.ServiceSettings);

        Assert.Equal(3000, back.SensorIntervalMs);
    }
}
