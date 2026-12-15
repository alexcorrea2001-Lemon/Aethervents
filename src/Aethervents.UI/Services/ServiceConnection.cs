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
    private static readonly TimeSpan PollIntervalDisconnected = TimeSpan.FromSeconds(2);
    private string _startMessage = "";

    private readonly DispatcherTimer _timer;
    private bool _isChecking;
    private bool _isConnected;
    private string _statusText = "Conectando con el servicio...";

    public ServiceConnection()
    {
        _timer = new DispatcherTimer { Interval = PollInterval };
        _timer.Tick += async (_, _) => await CheckAsync();
        StartServiceCommand = new RelayCommand(_ => _ = StartServiceAsync());
    }

    /// <summary>Arranca el servicio (si se cerró desde el Administrador de tareas, por ejemplo). Pide permiso de administrador.</summary>
    public RelayCommand StartServiceCommand { get; }

    /// <summary>Resultado del último «Iniciar servicio», junto al botón.</summary>
    public string StartMessage { get => _startMessage; private set => Set(ref _startMessage, value); }

    private async Task StartServiceAsync()
    {
        StartMessage = "Arrancando…";
        string? error = await Task.Run(ServiceStarter.Start);
        StartMessage = error ?? "";
        for (int i = 0; i < 10 && !IsConnected; i++)
        {
            await Task.Delay(1000);
            await CheckAsync();
        }
        if (!IsConnected && error is null)
            StartMessage = "El servicio no ha respondido. Prueba a reiniciar el equipo.";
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
            StartMessage = "";
            // Mientras el servicio sigue buscando hardware, se pregunta más a menudo para ver el progreso.
            _timer.Interval = Status.AllHardwareSeconds is null ? PollIntervalDisconnected : PollInterval;
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            Status = null;
            IsConnected = false;
            StatusText = "Servicio no disponible · solo se muestra la interfaz";
            _timer.Interval = PollIntervalDisconnected;
        }
        finally
        {
            _isChecking = false;
        }
    }
}
