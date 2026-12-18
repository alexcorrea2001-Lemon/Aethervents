using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;
using Aethervents.Core.Ipc;

namespace Aethervents.Core.Tests;

/// <summary>S5/A3: las órdenes delicadas solo las acepta el servicio si las pide un administrador.</summary>
[SupportedOSPlatform("windows")]
public class AdminPermissionTests
{
    [Fact]
    public void Solo_desbloquear_una_bomba_pide_administrador()
    {
        Assert.True(IpcPermissions.RequiresAdmin(IpcMessageTypes.FansUnlockPump));
        // «Todo a la BIOS» es el botón de seguridad: no se le pone ningún paso de más.
        Assert.False(IpcPermissions.RequiresAdmin(IpcMessageTypes.FansRelease));
        Assert.False(IpcPermissions.RequiresAdmin(IpcMessageTypes.FansSet));
        Assert.False(IpcPermissions.RequiresAdmin(IpcMessageTypes.LightingSet));
        Assert.False(IpcPermissions.RequiresAdmin(IpcMessageTypes.Status));
    }

    [Fact]
    public async Task Sin_administrador_el_servicio_rechaza_la_orden_sin_ejecutarla()
    {
        bool called = false;
        var dispatcher = new IpcDispatcher();
        dispatcher.Register(IpcMessageTypes.FansUnlockPump, (_, _) => { called = true; return Task.FromResult<JsonElement?>(null); });

        var json = await dispatcher.HandleAsync(Request(IpcMessageTypes.FansUnlockPump), callerIsAdmin: false);
        var response = JsonSerializer.Deserialize<IpcResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        Assert.False(called);
        Assert.False(response.Ok);
        Assert.Equal(IpcErrors.AdminRequired, response.Error);
    }

    [Fact]
    public async Task Por_defecto_no_se_supone_que_quien_llama_sea_administrador()
    {
        bool called = false;
        var dispatcher = new IpcDispatcher();
        dispatcher.Register(IpcMessageTypes.FansUnlockPump, (_, _) => { called = true; return Task.FromResult<JsonElement?>(null); });

        await dispatcher.HandleAsync(Request(IpcMessageTypes.FansUnlockPump));

        Assert.False(called);
    }

    [Fact]
    public async Task Con_administrador_la_orden_se_ejecuta()
    {
        bool called = false;
        var dispatcher = new IpcDispatcher();
        dispatcher.Register(IpcMessageTypes.FansUnlockPump, (_, _) => { called = true; return Task.FromResult<JsonElement?>(null); });

        await dispatcher.HandleAsync(Request(IpcMessageTypes.FansUnlockPump), callerIsAdmin: true);

        Assert.True(called);
    }

    [Fact]
    public async Task Las_ordenes_normales_no_piden_administrador()
    {
        bool called = false;
        var dispatcher = new IpcDispatcher();
        dispatcher.Register(IpcMessageTypes.FansRelease, (_, _) => { called = true; return Task.FromResult<JsonElement?>(null); });

        await dispatcher.HandleAsync(Request(IpcMessageTypes.FansRelease), callerIsAdmin: false);

        Assert.True(called);
    }

    [Fact]
    public async Task El_servicio_sabe_si_quien_se_conecta_es_administrador()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string name = "aethervents-prueba-" + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var waiting = server.WaitForConnectionAsync();
        await using var client = IpcClient.CreatePipe(name);
        var timeout = TimeSpan.FromSeconds(10);
        await client.ConnectAsync(5000);
        await waiting.WaitAsync(timeout);
        // El servidor solo puede leer la identidad del cliente después de recibir algo de él.
        // Sin búfer, escribir espera a que el otro lado lea: el servidor empieza a leer antes, como el servicio.
        var reading = server.ReadAsync(new byte[1]).AsTask();
        await client.WriteAsync(new byte[] { 1 }).AsTask().WaitAsync(timeout);
        await reading.WaitAsync(timeout);

        bool expected;
        using (var self = WindowsIdentity.GetCurrent())
            expected = new WindowsPrincipal(self).IsInRole(WindowsBuiltInRole.Administrator);

        bool actual = await Task.Run(() => IpcCallerIdentity.IsAdmin(server)).WaitAsync(timeout);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void La_orden_para_la_app_con_permiso_va_y_vuelve()
    {
        string id = "/lpc/nct6798d/control/5";

        var args = ElevatedCommand.Arguments(id);

        Assert.True(ElevatedCommand.TryParse(args, out var parsed));
        Assert.Equal(id, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("--bandeja")]
    [InlineData(ElevatedCommand.UnlockPumpFlag)]
    [InlineData(ElevatedCommand.UnlockPumpFlag + "|")]
    [InlineData(ElevatedCommand.UnlockPumpFlag + "|/lpc/x|--otra")]
    public void Argumentos_que_no_son_la_orden_se_ignoran(string? joined)
    {
        string[] args = joined is null ? [] : joined.Split('|');

        Assert.False(ElevatedCommand.TryParse(args, out _));
    }

    private static string Request(string type) =>
        JsonSerializer.Serialize(new { id = 1, type, payload = new { controlId = "x" } });
}
