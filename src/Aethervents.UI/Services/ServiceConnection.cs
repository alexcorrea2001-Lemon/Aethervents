using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Services;

/// <summary>
/// Comprueba cada pocos segundos si el servicio responde, para la barra de estado.
/// Solo funciona con la ventana abierta: con la aplicación en la bandeja no gasta nada.
/// </summary>
public sealed class ServiceConnection : ObservableObject
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private readonly DispatcherTimer _timer;
    private bool _isChecking;
    private bool _isConnected;
    private string _statusText = "Conectando con el servicio...";

    public ServiceConnection()
    {
        _timer = new DispatcherTimer { Interval = PollInterval };
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (Set(ref _isConnected, value))
                OnPropertyChanged(nameof(StatusBrush));
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public Brush StatusBrush =>
        (Brush)Application.Current.FindResource(IsConnected ? "Brush.Good" : "Brush.Warning");

    public ServiceStatus? Status { get; private set; }

    public void Start()
    {
        _timer.Start();
        _ = CheckAsync();
    }

    public void Stop() => _timer.Stop();

    private async Task CheckAsync()
    {
        if (_isChecking)
            return;
        _isChecking = true;
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.Status, null, TimeSpan.FromSeconds(1));
            if (!response.Ok)
                throw new IpcException(response.Error ?? "Respuesta de error.");

            Status = IpcPayload.Read(response.Payload, AetherventsJson.Default.ServiceStatus);
            IsConnected = true;
            StatusText = $"Servicio conectado · versión {Status.Version}";
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            Status = null;
            IsConnected = false;
            StatusText = "Servicio no disponible · solo se muestra la interfaz";
        }
        finally
        {
            _isChecking = false;
        }
    }
}
