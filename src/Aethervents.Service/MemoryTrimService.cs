using Aethervents.Core.Diagnostics;

namespace Aethervents.Service;

/// <summary>
/// Un minuto después de arrancar libera la memoria usada solo durante el inicio,
/// como se validó en la Fase 0.
/// </summary>
public sealed class MemoryTrimService(ILogger<MemoryTrimService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        MemoryTrim.Now();
        logger.LogInformation("Memoria de arranque liberada.");
    }
}
