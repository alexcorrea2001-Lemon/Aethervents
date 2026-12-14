using System.Diagnostics;
using Aethervents.Core.Diagnostics;

namespace Aethervents.Service;

/// <summary>
/// Mide la RAM (memoria privada en uso) y la CPU del servicio cada 5 s para Ajustes > Rendimiento, y cada 10 minutos
/// apunta la media en el registro: así se puede comprobar el objetivo de menos de 50 MB con la ventana cerrada.
/// </summary>
public sealed class UsageMonitor(ServiceState state, ILogger<UsageMonitor> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LogEvery = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var meter = new CpuMeter();
        var clock = Stopwatch.StartNew();
        var lastLog = TimeSpan.Zero;
        double cpuSum = 0, memSum = 0;
        int samples = 0;
        using var process = Process.GetCurrentProcess();

        while (!stoppingToken.IsCancellationRequested)
        {
            process.Refresh();
            double cpu = meter.Sample(process.TotalProcessorTime, clock.Elapsed, Environment.ProcessorCount);
            double? mb = ProcessUsage.PrivateWorkingSetMb(process);
            state.SetUsage(mb is { } m ? Math.Round(m, 1) : null, Math.Round(cpu, 2));

            if (mb is { } memory)
            {
                memSum += memory;
                cpuSum += cpu;
                samples++;
            }
            if (clock.Elapsed - lastLog >= LogEvery && samples > 0)
            {
                logger.LogInformation("Consumo del servicio (media de {Minutes:0} min): {Memory:0.0} MB de RAM, {Cpu:0.00} % de CPU.",
                    (clock.Elapsed - lastLog).TotalMinutes, memSum / samples, cpuSum / samples);
                lastLog = clock.Elapsed;
                memSum = cpuSum = 0;
                samples = 0;
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
