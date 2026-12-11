using System.Diagnostics;
using System.Net.Sockets;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;

namespace Aethervents.Service;

/// <summary>
/// Iluminación: se conecta al servidor SDK de OpenRGB, que es quien habla con el hardware, y le envía el color
/// del efecto elegido. Desactivada no se conecta ni toca nada. No abre OpenRGB: lo hace la app con el usuario.
/// </summary>
public sealed class LightingController(ServiceState state, ILogger<LightingController> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ResendEvery = TimeSpan.FromSeconds(10);

    private OpenRgbClient? _client;
    private OpenRgbDevice[] _devices = [];
    private readonly HashSet<int> _customMode = [];
    private readonly Dictionary<int, RgbColor> _lastSent = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private DateTime _lastResend = DateTime.MinValue;
    /// <summary>Color del ajuste general (vista previa y dispositivos que lo siguen).</summary>
    private RgbColor? _generalColor;
    /// <summary>Color actual de cada dispositivo, por índice.</summary>
    private readonly Dictionary<int, RgbColor> _current = [];
    private string _lastPublishKey = "";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan wait;
            try
            {
                wait = await StepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or SocketException or FormatException or ObjectDisposedException)
            {
                logger.LogInformation("Conexión con OpenRGB perdida: {Message}", ex.Message);
                Disconnect("Se perdió la conexión con OpenRGB. Reintentando...");
                wait = RetryDelay;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error en la iluminación.");
                Disconnect("Error en la iluminación. Reintentando...");
                wait = RetryDelay;
            }

            try
            {
                await state.WaitForLightingAsync(wait, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        Disconnect(null);
    }

    /// <summary>Un paso: conectar si hace falta, leer dispositivos si cambiaron y enviar el color. Devuelve cuánto esperar.</summary>
    private async Task<TimeSpan> StepAsync(CancellationToken ct)
    {
        var settings = state.GetLightingSettings();

        if (!settings.Enabled)
        {
            // Desactivada: se suelta OpenRGB para que el usuario lo use con su propio perfil.
            if (_client is not null)
                Disconnect(null);
            Publish(settings, connected: false, "Desactivada: Aethervents no toca las luces.", null);
            return TimeSpan.FromSeconds(30);
        }

        if (_client is null)
        {
            try
            {
                _client = await OpenRgbClient.ConnectAsync(settings.Port, ct);
                _devices = [];
                logger.LogInformation("Conectado a OpenRGB (protocolo {Version}).", _client.Version);
            }
            catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
            {
                Publish(settings, connected: false,
                    "No se encuentra OpenRGB. Ábrelo y activa su servidor (pestaña «SDK Server» → «Start Server»).", null);
                return RetryDelay;
            }
        }

        await _client.DrainAsync(ct);
        if (_devices.Length == 0 || _client.DeviceListChanged || state.TakeLightingRescan())
        {
            _devices = await _client.GetDevicesAsync(ct);
            _customMode.Clear();
            _lastSent.Clear();
            _current.Clear();
        }

        var enabled = _devices.Where(d => IsEnabled(settings, d) && d.LedCount > 0).ToArray();
        foreach (var device in enabled)
            if (_customMode.Add(device.Index))
                await _client.SetCustomModeAsync(device.Index, ct);
        // Un dispositivo que se desactiva deja de recibir colores y se queda como esté.
        _customMode.RemoveWhere(i => enabled.All(d => d.Index != i));
        // Al volver a activarlo se envía su color desde cero (y Temperatura no parte de un color viejo).
        foreach (var index in _lastSent.Keys.Where(i => enabled.All(d => d.Index != i)).ToArray())
        {
            _lastSent.Remove(index);
            _current.Remove(index);
        }

        var (cpu, gpu) = CurrentTemperatures();
        double seconds = _clock.Elapsed.TotalSeconds;
        var general = settings.General;
        // En Temperatura el color va hacia el nuevo poco a poco (los sensores dan saltos de 1 °C).
        var generalColor = LightingFrame.Smooth(general.Mode, _generalColor, LightingFrame.Target(general, seconds, cpu, gpu));
        _generalColor = generalColor;

        // El ritmo lo marcan los efectos que se ven: el general solo si algún dispositivo lo sigue (o no hay ninguno, por la vista previa).
        var active = new List<LightingEffect>();
        if (enabled.Length == 0 || enabled.Any(d => !settings.IsCustom(d.Key)))
            active.Add(general);
        bool resend = DateTime.UtcNow - _lastResend >= ResendEvery;
        foreach (var device in enabled)
        {
            RgbColor color;
            if (settings.Custom.TryGetValue(device.Key, out var own) && own is not null)
            {
                active.Add(own);
                color = LightingFrame.Smooth(own.Mode, _current.TryGetValue(device.Index, out var prev) ? prev : null,
                    LightingFrame.Target(own, seconds, cpu, gpu));
            }
            else
            {
                color = generalColor;
            }
            _current[device.Index] = color;

            if (!resend && _lastSent.TryGetValue(device.Index, out var sent) && sent == color)
                continue;
            await _client.SetColorAsync(device, color, ct);
            _lastSent[device.Index] = color;
        }
        if (resend)
            _lastResend = DateTime.UtcNow;

        string? note = _devices.Length == 0
            ? "OpenRGB no ha encontrado ningún dispositivo."
            : enabled.Length == 0 ? "No hay ningún dispositivo activado." : null;
        Publish(settings, connected: true, note, LightingEffects.Temperature(general.Source, cpu, gpu), generalColor, cpu, gpu);

        return LightingFrame.NextDelay(active);
    }

    /// <summary>La memoria RAM va apagada salvo que el usuario la active; el resto va activado salvo que lo desactive.</summary>
    private static bool IsEnabled(LightingSettings settings, OpenRgbDevice device) =>
        OpenRgbProtocol.IsOffByDefault(device.Type)
            ? settings.ExtraDevices.Contains(device.Key)
            : !settings.DisabledDevices.Contains(device.Key);

    private (float? Cpu, float? Gpu) CurrentTemperatures()
    {
        if (state.GetSnapshot() is not { } snapshot)
            return (null, null);
        var summary = SensorSummary.From(snapshot);
        return (summary.Cpu?.Temperature?.Value, summary.Gpu?.Temperature?.Value);
    }

    private void Publish(LightingSettings settings, bool connected, string? note, float? temperature, RgbColor? color = null,
        float? cpu = null, float? gpu = null)
    {
        var devices = _devices.Select(d => new LightingDeviceInfo(
            d.Key, d.Name, OpenRgbProtocol.TypeName(d.Type), d.Zones.Length, d.LedCount,
            IsEnabled(settings, d), OpenRgbProtocol.IsSupportedType(d.Type),
            Custom: settings.IsCustom(d.Key),
            Mode: settings.EffectFor(d.Key).Mode,
            CurrentColor: _current.TryGetValue(d.Index, out var c) ? c.ToHex() : null)).ToArray();
        state.PublishLighting(new LightingStatus(connected, note, devices, settings, color?.ToHex(), temperature,
            connected ? $"OpenRGB (protocolo {_client?.Version})" : null, cpu, gpu));

        // Solo se registra el cambio de situación, no cada paso del efecto.
        string key = $"{connected}|{note}|{devices.Length}";
        if (key != _lastPublishKey)
        {
            _lastPublishKey = key;
            if (note is not null)
                logger.LogInformation("Iluminación: {Note}", note);
        }
    }

    private void Disconnect(string? note)
    {
        _client?.Dispose();
        _client = null;
        _devices = [];
        _customMode.Clear();
        _lastSent.Clear();
        _current.Clear();
        _generalColor = null;
        if (note is not null)
            state.PublishLighting(new LightingStatus(false, note, [], state.GetLightingSettings()));
    }
}
