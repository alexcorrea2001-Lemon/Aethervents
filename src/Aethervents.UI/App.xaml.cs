using System.Windows;
using Aethervents.Core;
using Aethervents.Core.Json;
using Aethervents.Core.Settings;
using Aethervents.UI.Services;

namespace Aethervents.UI;

public partial class App : Application
{
    private const string MutexName = @"Local\Aethervents.UI";
    private const string ShowEventName = @"Local\Aethervents.UI.Show";

    private Mutex? _singleInstance;
    private EventWaitHandle? _showEvent;
    private AlertMonitor? _alerts;
    private TrayIcon? _tray;
    private MainWindow? _window;

    public static JsonSettingsStore<UiSettings> UiStore { get; } =
        new(AetherventsPaths.UiSettingsFile, SettingsJson.Default.UiSettings, s => s.Normalize());

    /// <summary>Ajustes de la interfaz guardados y vigentes.</summary>
    public static UiSettings UiSettings { get; set; } = new();

    public static ServiceConnection Connection { get; } = new();

    public static new App Current => (App)Application.Current;

    /// <summary>Las pruebas solo necesitan los estilos: ni icono en la bandeja, ni avisos, ni OpenRGB.</summary>
    internal static bool OnlyResources { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        if (OnlyResources)
            return;
        base.OnStartup(e);
        CrashLog.Attach(this);

        // Copia abierta con permiso de administrador solo para «No es una bomba»: no es la app normal.
        if (Aethervents.Core.Ipc.ElevatedCommand.TryParse(e.Args, out var pumpId))
        {
            _ = RunElevatedCopyAsync(pumpId);
            return;
        }

        // Una sola instancia: si ya hay una abierta, se le pide que muestre su ventana.
        _singleInstance = new Mutex(true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            if (EventWaitHandle.TryOpenExisting(ShowEventName, out var existing))
            {
                existing.Set();
                existing.Dispose();
            }
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }
        ListenForShowRequests();

        UiSettings = UiStore.Load();
        // El instalador puede haber dejado puesto el inicio con Windows: que Ajustes lo refleje.
        if (!UiSettings.StartWithWindows && StartupRegistration.IsSet())
            UiSettings.StartWithWindows = true;
        // Solo se habla con el canal del servicio de verdad, no con uno creado por otro programa.
        Aethervents.Core.Ipc.IpcClient.RequireTrustedServer = true;
        ThemeManager.Apply(UiSettings);
        _tray = new TrayIcon(ShowMainWindow, ExitApplication);
        _alerts = new AlertMonitor(alert => _tray?.ShowAlert(alert.Title, alert.Message),
            (up, status) => _tray?.ShowStatus(up, status));
        _alerts.Start();

        _ = StartOpenRgbIfNeededAsync();

        bool startInTray = e.Args.Contains("--bandeja", StringComparer.OrdinalIgnoreCase);
        if (startInTray)
            MemoryTrimmer.TrimSoon();
        else
            ShowMainWindow();
    }

    /// <summary>
    /// Al arrancar: si la iluminación está activa y OpenRGB no responde, lo abre (si se indicó su ruta).
    /// Se espera un poco para dar tiempo al servicio y a un OpenRGB que se abra solo con Windows.
    /// </summary>
    private static async Task StartOpenRgbIfNeededAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            OpenRgbLauncher.EnsureRunning(await LightingClient.GetStatusAsync());
            OpenRgbLauncher.StartWatching();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // Sin servicio o sin OpenRGB: no pasa nada; se reintenta desde Iluminación.
        }
    }

    private async Task RunElevatedCopyAsync(string controlId)
    {
        int code = await PumpUnlock.RunAsElevatedCopyAsync(controlId);
        Shutdown(code);
    }

    public void ShowMainWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Closed += OnMainWindowClosed;
            _window.Show();
            Connection.Start();
        }
        else
        {
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = WindowState.Normal;
            _window.Activate();
        }
    }

    public void ExitApplication()
    {
        Connection.Stop();
        _alerts?.Stop();
        OpenRgbLauncher.StopWatching();
        _tray?.Dispose();
        _tray = null;
        _showEvent?.Dispose();
        if (_singleInstance is not null)
        {
            try
            {
                _singleInstance.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // No era de este hilo: se libera igualmente al terminar el proceso.
            }
            _singleInstance.Dispose();
            _singleInstance = null;
        }
        Shutdown();

        // Si algo retiene el proceso, que no se quede vivo sin ventana impidiendo volver a abrir la app.
        var killer = new Thread(() =>
        {
            Thread.Sleep(3000);
            Environment.Exit(0);
        }) { IsBackground = true, Name = "Aethervents.ExitGuard" };
        killer.Start();
    }

    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        _window = null;
        ViewModels.MainViewModel.OnWindowClosed();
        Connection.Stop();

        if (UiSettings.CloseBehavior == CloseBehavior.Exit)
        {
            ExitApplication();
            return;
        }

        // La ventana se destruye para liberar su memoria; la aplicación sigue en la bandeja.
        _tray?.ShowHint();
        MemoryTrimmer.TrimSoon();
    }

    private void ListenForShowRequests()
    {
        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showEvent = showEvent;
        var thread = new Thread(() =>
        {
            try
            {
                while (showEvent.WaitOne())
                    Dispatcher.BeginInvoke(new Action(ShowMainWindow));
            }
            catch (ObjectDisposedException)
            {
                // La aplicación se está cerrando.
            }
        })
        {
            IsBackground = true,
            Name = "Aethervents.ShowListener",
        };
        thread.Start();
    }
}
