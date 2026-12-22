using System.IO;
using System.Windows.Threading;
using Aethervents.Core.Alerts;
using Aethervents.Core.Sensors;

namespace Aethervents.UI.Services;

/// <summary>
/// Vigila cada 10 s (también con la ventana cerrada, desde la bandeja) y muestra un aviso de Windows si el procesador
/// o la gráfica se calientan mucho, si un ventilador se para, si la bomba va lenta o si el servicio se detiene.
/// Con «Notificaciones» apagado no pregunta nada al servicio: el icono pregunta él solo al pasar el ratón.
/// </summary>
public sealed class AlertMonitor
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly AlertEngine _engine = new();
    private readonly DispatcherTimer _timer;
    private readonly Action<Alert> _show;
    private readonly Action<bool, WatchStatus?>? _onRead;
    private bool _busy;

    /// <param name="onRead">Recibe cada lectura, para el texto del icono de la bandeja.</param>
    public AlertMonitor(Action<Alert> show, Action<bool, WatchStatus?>? onRead = null)
    {
        _show = show;
        _onRead = onRead;
        _timer = new DispatcherTimer { Interval = Interval };
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    public void Start() => _timer.Start();

    /// <summary>Los ventiladores tal como los miran los avisos (también la línea «Todo en orden» del Inicio).</summary>
    public static FanAlertInput[] FanInputs(Aethervents.Core.Fans.FanStatus? fans) => FanInputs(WatchStatus.FansFrom(fans));

    private static FanAlertInput[] FanInputs(IEnumerable<WatchFan> fans)
    {
        var prefs = SensorPreferencesService.Instance.Current;
        return fans
            .Select(f => new FanAlertInput(f.ControlId, f.FanId is { } id ? prefs.DisplayName(id, f.Name, SensorKind.Fan) : f.Name,
                f.Rpm, f.Duty, f.EverSpun, f.IsPump))
            .ToArray();
    }

    public void Stop() => _timer.Stop();

    private async Task CheckAsync()
    {
        if (_busy || !App.UiSettings.Notifications)
            return;
        _busy = true;
        try
        {
            var (up, status) = await WatchClient.GetAsync();
            _onRead?.Invoke(up, status);
            var input = new AlertInput(up, status?.Cpu, status?.Gpu, FanInputs(status?.Fans ?? []));
            foreach (var alert in _engine.Check(input, DateTimeOffset.UtcNow, App.UiSettings.Alerts))
            {
                AlertLogService.Add(alert);
                _show(alert);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            // Un fallo puntual al preguntar: se reintenta en la siguiente vuelta.
        }
        finally
        {
            _busy = false;
        }
    }
}
