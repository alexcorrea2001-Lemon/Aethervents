using System.IO;
using System.Windows.Threading;
using Aethervents.Core.Alerts;
using Aethervents.Core.Sensors;

namespace Aethervents.UI.Services;

/// <summary>
/// Vigila cada 10 s (también con la ventana cerrada, desde la bandeja) y muestra un aviso de Windows si el procesador
/// o la gráfica se calientan mucho, si un ventilador se para, si la bomba va lenta o si el servicio se detiene.
/// Con «Notificaciones» apagado no pregunta nada al servicio.
/// </summary>
public sealed class AlertMonitor
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly AlertEngine _engine = new();
    private readonly DispatcherTimer _timer;
    private readonly Action<Alert> _show;
    private bool _busy;

    public AlertMonitor(Action<Alert> show)
    {
        _show = show;
        _timer = new DispatcherTimer { Interval = Interval };
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    public void Start() => _timer.Start();

    /// <summary>Los ventiladores tal como los miran los avisos (también la línea «Todo en orden» del Inicio).</summary>
    public static FanAlertInput[] FanInputs(Aethervents.Core.Fans.FanStatus? fans)
    {
        var prefs = SensorPreferencesService.Instance.Current;
        return fans?.Channels
            .Select(c => new FanAlertInput(
                c.ControlId,
                c.FanId is { } id ? prefs.DisplayName(id, c.Name, SensorKind.Fan) : c.Name,
                c.Rpm, c.Duty, c.EverSpun,
                // Bomba: bloqueada como bomba y con lectura alguna vez (no un conector vacío).
                IsPump: c.LockReason is not null && !c.IsGpu))
            .ToArray() ?? [];
    }

    public void Stop() => _timer.Stop();

    private async Task CheckAsync()
    {
        if (_busy || !App.UiSettings.Notifications)
            return;
        _busy = true;
        try
        {
            var fans = await FanClient.GetStatusAsync();
            var snapshot = await SensorClient.GetSnapshotAsync();
            var summary = snapshot is null ? null : SensorSummary.From(snapshot);
            var input = new AlertInput(fans is not null || snapshot is not null,
                summary?.Cpu?.Temperature?.Value, summary?.Gpu?.Temperature?.Value, FanInputs(fans));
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
