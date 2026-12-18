using System.Diagnostics;
using System.Globalization;
using System.Windows;
using Aethervents.Core.Diagnostics;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>
/// Ajustes > Rendimiento: RAM y CPU del servicio y de la app en vivo, y «Copiar diagnóstico» para pegar en el chat.
/// </summary>
public sealed class PerformanceViewModel : ObservableObject
{
    /// <summary>Objetivo del proyecto con la ventana cerrada.</summary>
    public const double TargetMb = 50;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly CpuMeter _appCpu = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly string _appVersion;
    private string _serviceText = "Midiendo…";
    private string _appText = "Midiendo…";
    private string? _copyMessage;
    private bool _serviceOverTarget;
    private ServiceStatus? _service;
    private double? _appMb;
    private double _appCpuPercent;

    public PerformanceViewModel(string appVersion)
    {
        _appVersion = appVersion;
        CopyDiagnosticCommand = new RelayCommand(async _ => await CopyDiagnosticAsync());
    }

    public string ServiceText { get => _serviceText; private set => Set(ref _serviceText, value); }
    public string AppText { get => _appText; private set => Set(ref _appText, value); }

    /// <summary>El servicio pasa de 50 MB (se marca en otro color).</summary>
    public bool ServiceOverTarget { get => _serviceOverTarget; private set => Set(ref _serviceOverTarget, value); }

    public string TargetText { get; } =
        $"Objetivo: menos de {TargetMb.ToString("0", Inv)} MB de RAM con la ventana cerrada (solo cuenta el servicio y el icono de la bandeja). Con la ventana abierta la app gasta más.";

    public string? CopyMessage
    {
        get => _copyMessage;
        private set
        {
            if (Set(ref _copyMessage, value))
                OnPropertyChanged(nameof(HasCopyMessage));
        }
    }

    public bool HasCopyMessage => !string.IsNullOrEmpty(_copyMessage);
    public RelayCommand CopyDiagnosticCommand { get; }

    public async Task<int?> RefreshAsync()
    {
        _service = await GetServiceStatusAsync();
        if (_service is null)
        {
            ServiceText = "El servicio no responde.";
            ServiceOverTarget = false;
        }
        else
        {
            ServiceText = $"{Mb(_service.MemoryMb)} · {Cpu(_service.CpuPercent)}";
            ServiceOverTarget = _service.MemoryMb > TargetMb;
        }

        using var process = Process.GetCurrentProcess();
        _appMb = ProcessUsage.PrivateWorkingSetMb(process);
        _appCpuPercent = _appCpu.Sample(process.TotalProcessorTime, _clock.Elapsed, Environment.ProcessorCount);
        AppText = $"{Mb(_appMb)} · {Cpu(_appCpuPercent)}";
        return null;
    }

    private async Task CopyDiagnosticAsync()
    {
        CopyMessage = "Preparando…";
        var service = await GetServiceStatusAsync();
        var sensors = await SensorClient.GetSnapshotAsync();
        var fans = await FanClient.GetStatusAsync();
        var lighting = await LightingClient.GetStatusAsync();
        var activity = await ActivityClient.GetAsync();
        string text = DiagnosticReport.Build(new DiagnosticInput(_appVersion,
            $"{Environment.OSVersion.VersionString}, {Environment.ProcessorCount} hilos",
            service, sensors, fans, lighting, _appMb, _appCpuPercent, activity));
        try
        {
            Clipboard.SetText(text);
            CopyMessage = "Copiado. Pégalo en el chat.";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            CopyMessage = "No se pudo copiar: otro programa está usando el portapapeles. Prueba otra vez.";
        }
    }

    private static async Task<ServiceStatus?> GetServiceStatusAsync()
    {
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.Status, null, TimeSpan.FromSeconds(2));
            return response.Ok ? IpcPayload.Read(response.Payload, AetherventsJson.Default.ServiceStatus) : null;
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return null;
        }
    }

    private static string Mb(double? mb) => mb is { } v ? $"{v.ToString("0.0", Inv)} MB de RAM" : "RAM sin medir";

    private static string Cpu(double? cpu) => cpu is { } v ? $"{v.ToString("0.0", Inv)} % de CPU" : "CPU sin medir";
}
