using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Aethervents.Core.Ipc;

namespace Aethervents.Service;

/// <summary>
/// Servidor del canal IPC local. Acepta hasta <see cref="MaxConnections"/> conexiones a la vez.
/// Seguridad: solo usuarios autenticados de este equipo; el acceso por red está denegado.
/// </summary>
public sealed class PipeServer(IpcDispatcher dispatcher, ILogger<PipeServer> logger) : BackgroundService
{
    private const int MaxConnections = 4;
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        bool firstInstance = true;
        logger.LogInformation("Canal IPC escuchando en \\\\.\\pipe\\{Pipe}", IpcProtocol.PipeName);

        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                server = CreateServer(firstInstance);
                firstInstance = false;
            }
            catch (UnauthorizedAccessException) when (!firstInstance)
            {
                await DelayQuietly(TimeSpan.FromMilliseconds(500), stoppingToken);
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                // Otro proceso ya creó la canalización: posible suplantación del servicio.
                logger.LogCritical("La canalización {Pipe} ya existe y no es de este servicio. Se detiene el canal IPC.", IpcProtocol.PipeName);
                return;
            }
            catch (IOException)
            {
                // Todas las instancias están ocupadas: se espera a que se libere una.
                await DelayQuietly(TimeSpan.FromMilliseconds(500), stoppingToken);
                continue;
            }

            try
            {
                await server.WaitForConnectionAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync();
                break;
            }
            catch (IOException)
            {
                // El cliente se fue antes de terminar de conectar. Sin esto se paraba el servicio entero.
                await server.DisposeAsync();
                continue;
            }

            _ = HandleConnectionAsync(server, stoppingToken);
        }
    }

    private async Task HandleConnectionAsync(NamedPipeServerStream server, CancellationToken stoppingToken)
    {
        await using (server)
        {
            var channel = new IpcChannel(server);
            bool? isAdmin = null;
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    idle.CancelAfter(IdleTimeout);

                    var request = await channel.ReadMessageAsync(idle.Token);
                    if (request is null)
                        break;

                    // Se mira una vez por conexión, tras leer el primer mensaje (antes Windows no lo permite).
                    isAdmin ??= IpcCallerIdentity.IsAdmin(server);
                    var response = await dispatcher.HandleAsync(request, stoppingToken, isAdmin.Value);
                    await channel.WriteMessageAsync(response, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException)
            {
                logger.LogDebug("Conexión IPC cerrada: {Reason}", ex.Message);
            }
        }
    }

    private static NamedPipeServerStream CreateServer(bool firstInstance)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));

        // Quien ejecuta el servicio necesita crear más instancias (en consola, el propio usuario).
        using var self = WindowsIdentity.GetCurrent();
        if (self.User is not null)
            security.AddAccessRule(new PipeAccessRule(self.User, PipeAccessRights.FullControl, AccessControlType.Allow));

        // FirstPipeInstance hace fallar el arranque si otro proceso se adelantó con el mismo nombre.
        var options = PipeOptions.Asynchronous | (firstInstance ? PipeOptions.FirstPipeInstance : PipeOptions.None);

        return NamedPipeServerStreamAcl.Create(
            IpcProtocol.PipeName, PipeDirection.InOut, MaxConnections,
            PipeTransmissionMode.Byte, options, 0, 0, security);
    }

    private static async Task DelayQuietly(TimeSpan delay, CancellationToken token)
    {
        try { await Task.Delay(delay, token); }
        catch (OperationCanceledException) { }
    }
}
