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
    /// <summary>Dispositivos en un modo propio del hardware, con lo último que se les envió.</summary>
    private readonly Dictionary<int, string> _hardwareApplied = [];
    private string[] _profiles = [];
    private readonly Dictionary<int, RgbColor> _lastSent = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private DateTime _lastResend = DateTime.MinValue;
    /// <summary>Color del ajuste general (vista previa y dispositivos que lo siguen).</summary>
    private RgbColor? _generalColor;
    /// <summary>Color actual de cada dispositivo, por índice.</summary>
    private readonly Dictionary<int, RgbColor> _current = [];
    /// <summary>I5: color actual de cada zona con modo propio, por dispositivo y nombre de zona.</summary>
    private readonly Dictionary<(int Device, string Zone), RgbColor> _zoneCurrent = [];
    /// <summary>I5: lo último enviado LED a LED a los dispositivos con zonas.</summary>
    private readonly Dictionary<int, RgbColor[]> _lastSentLeds = [];
    private string _lastPublishKey = "";
    private readonly LightingAlert _alert = new();
    private bool _alerting;
    private static readonly TimeSpan PublishEvery = TimeSpan.FromMilliseconds(250);
    private TimeSpan _lastPublish = TimeSpan.Zero;
    /// <summary>Temperaturas de la última lectura: con un efecto animado se piden 25 veces por segundo y cambian cada 2 s.</summary>
    private (SensorSnapshot? Snapshot, float? Cpu, float? Gpu) _temperatures;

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
                state.LogActivity("Se perdió la conexión con OpenRGB: las luces se quedan como estaban.");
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
            {
                await RestoreProfileAsync(settings, ct);
                Disconnect(null);
            }
            Publish(settings, connected: false, "Desactivada: Aethervents no toca las luces.", null);
            return TimeSpan.FromSeconds(30);
        }

        if (_client is null)
        {
            try
            {
                _client = await OpenRgbClient.ConnectAsync(settings.Port, ct);
                _devices = [];
                _profiles = await _client.GetProfilesAsync(ct);
                logger.LogInformation("Conectado a OpenRGB (protocolo {Version}).", _client.Version);
                state.LogActivity("Conectado a OpenRGB: Aethervents controla las luces.");
            }
            catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
            {
                Publish(settings, connected: false,
                    "No se encuentra OpenRGB. Ábrelo y activa su servidor (pestaña «SDK Server» → «Start Server»).", null);
                return RetryDelay;
            }
        }

        await _client.DrainAsync(ct);
        bool rescan = state.TakeLightingRescan();
        if (_devices.Length == 0 || _client.DeviceListChanged || rescan)
        {
            _devices = await _client.GetDevicesAsync(ct);
            if (rescan)
                _profiles = await _client.GetProfilesAsync(ct);
            _customMode.Clear();
            _hardwareApplied.Clear();
            _lastSent.Clear();
            _current.Clear();
            _zoneCurrent.Clear();
            _lastSentLeds.Clear();
        }

        // H2: con un problema grave se usan otros ajustes (todo en rojo); a la interfaz se le siguen dando los del usuario.
        var userSettings = settings;
        bool alerting = state.GetSettings().LightsAlert && _alert.Update(DateTimeOffset.UtcNow, state.GetFanStatus());
        if (alerting)
            settings = LightingAlert.Override(settings);
        if (alerting != _alerting)
        {
            _alerting = alerting;
            state.LogActivity(alerting ? "Las luces avisan en rojo: mucho calor o la bomba va lenta." : "Las luces dejan de avisar: todo ha vuelto a la normalidad.");
        }

        var enabled = _devices.Where(d => IsEnabled(settings, d) && d.LedCount > 0).ToArray();
        foreach (var device in enabled)
        {
            var effect = settings.EffectFor(device.Key);
            if (effect.Mode == LightingMode.Hardware && HardwareEffects.Find(device, effect.HardwareMode) is { } found)
            {
                // Efecto del propio dispositivo: se le manda una vez (y otra cuando cambia), no cada vuelta.
                _customMode.Remove(device.Index);
                var setting = HardwareEffects.Configure(found.Mode, effect);
                if (!_hardwareApplied.TryGetValue(device.Index, out var applied) || applied != setting.Key)
                {
                    await _client.SetModeAsync(device, found.Index, setting, ct);
                    _hardwareApplied[device.Index] = setting.Key;
                }
            }
            else
            {
                // Con un modo que el dispositivo no conoce, Hardware se queda en el color fijo.
                _hardwareApplied.Remove(device.Index);
                if (_customMode.Add(device.Index))
                    await _client.SetCustomModeAsync(device.Index, ct);
            }
        }
        // Un dispositivo que se desactiva deja de recibir colores y se queda como esté.
        _customMode.RemoveWhere(i => enabled.All(d => d.Index != i));
        foreach (var index in _hardwareApplied.Keys.Where(i => enabled.All(d => d.Index != i)).ToArray())
            _hardwareApplied.Remove(index);
        // Al volver a activarlo se envía su color desde cero (y Temperatura no parte de un color viejo).
        foreach (var index in _lastSent.Keys.Where(i => enabled.All(d => d.Index != i)).ToArray())
        {
            _lastSent.Remove(index);
            _current.Remove(index);
            _lastSentLeds.Remove(index);
        }
        foreach (var key in _zoneCurrent.Keys.Where(k => enabled.All(d => d.Index != k.Device)).ToArray())
            _zoneCurrent.Remove(key);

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
            if (_hardwareApplied.ContainsKey(device.Index))
            {
                // Lo lleva el propio dispositivo: no se envía nada, solo se anota el color para la vista previa.
                active.Add(settings.EffectFor(device.Key));
                _current[device.Index] = RgbColor.Parse(settings.EffectFor(device.Key).Color, RgbColor.Black);
                continue;
            }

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

            if (own is not null && (LightingZones.Applies(own) || LightingLeds.Applies(own)))
            {
                // I5/I6: cada zona con su color y cada LED con el suyo; un solo paquete con todos los LED.
                var zoneColors = new Dictionary<string, RgbColor>(StringComparer.Ordinal);
                foreach (var zone in LightingZones.Applies(own) ? device.Zones : Array.Empty<OpenRgbZone>())
                {
                    if (zone.LedCount == 0 || !own.Zones!.TryGetValue(zone.Name, out var zoneEffect) || zoneColors.ContainsKey(zone.Name))
                        continue;
                    active.Add(zoneEffect);
                    var key = (device.Index, zone.Name);
                    var zoneColor = LightingFrame.Smooth(zoneEffect.Mode, _zoneCurrent.TryGetValue(key, out var zprev) ? zprev : null,
                        LightingFrame.Target(zoneEffect, seconds, cpu, gpu));
                    _zoneCurrent[key] = zoneColor;
                    zoneColors[zone.Name] = zoneColor;
                }
                var leds = LightingLeds.Applies(own)
                    ? LightingLeds.Compose(device.LedCount, own.Leds, own.Brightness)
                    : LightingZones.Compose(device.Zones, device.LedCount, color, zoneColors);
                _lastSent.Remove(device.Index);
                if (!resend && _lastSentLeds.TryGetValue(device.Index, out var sentLeds) && sentLeds.AsSpan().SequenceEqual(leds))
                    continue;
                await _client.SetLedsAsync(device, leds, ct);
                _lastSentLeds[device.Index] = leds;
                continue;
            }

            _lastSentLeds.Remove(device.Index);
            foreach (var key in _zoneCurrent.Keys.Where(k => k.Device == device.Index).ToArray())
                _zoneCurrent.Remove(key);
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
        // Con un efecto animado, el estado para la interfaz (que lo pide una vez por segundo) no se rehace en cada fotograma.
        var delay = LightingFrame.NextDelay(active);
        if (delay != LightingFrame.AnimatedDelay || _clock.Elapsed - _lastPublish >= PublishEvery)
        {
            _lastPublish = _clock.Elapsed;
            Publish(userSettings, connected: true, note, LightingEffects.Temperature(general.Source, cpu, gpu), generalColor, cpu, gpu);
        }

        return delay;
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
        if (!ReferenceEquals(snapshot, _temperatures.Snapshot))
        {
            var summary = SensorSummary.From(snapshot);
            _temperatures = (snapshot, summary.Cpu?.Temperature?.Value, summary.Gpu?.Temperature?.Value);
        }
        return (_temperatures.Cpu, _temperatures.Gpu);
    }

    private void Publish(LightingSettings settings, bool connected, string? note, float? temperature, RgbColor? color = null,
        float? cpu = null, float? gpu = null)
    {
        var devices = _devices.Select(d => new LightingDeviceInfo(
            d.Key, d.Name, OpenRgbProtocol.TypeName(d.Type), d.Zones.Length, d.LedCount,
            IsEnabled(settings, d), OpenRgbProtocol.IsSupportedType(d.Type),
            Custom: settings.IsCustom(d.Key),
            Mode: settings.EffectFor(d.Key).Mode,
            CurrentColor: _current.TryGetValue(d.Index, out var c) ? c.ToHex() : null,
            HardwareModes: HardwareEffects.ModeNames(d),
            ZoneList: ZoneInfo(settings, d),
            LedNames: d.LedNames)).ToArray();
        state.PublishLighting(new LightingStatus(connected, note, devices, settings, color?.ToHex(), temperature,
            connected ? $"OpenRGB (protocolo {_client?.Version})" : null, cpu, gpu, _profiles));

        // Solo se registra el cambio de situación, no cada paso del efecto.
        string key = $"{connected}|{note}|{devices.Length}";
        if (key != _lastPublishKey)
        {
            _lastPublishKey = key;
            if (note is not null)
                logger.LogInformation("Iluminación: {Note}", note);
        }
    }

    /// <summary>I5: las zonas del dispositivo con su color actual (las de 0 LED también, para avisar).</summary>
    private LightingZoneInfo[] ZoneInfo(LightingSettings settings, OpenRgbDevice device)
    {
        var effect = settings.EffectFor(device.Key);
        bool applies = settings.IsCustom(device.Key) && LightingZones.Applies(effect);
        string? deviceColor = _current.TryGetValue(device.Index, out var c) ? c.ToHex() : null;
        return device.Zones.Select(z =>
        {
            bool own = effect.Zones?.ContainsKey(z.Name) == true;
            string? color = applies && own && _zoneCurrent.TryGetValue((device.Index, z.Name), out var zc) ? zc.ToHex() : deviceColor;
            return new LightingZoneInfo(z.Name, (int)z.LedCount, color, own);
        }).ToArray();
    }

    /// <summary>Al dejar de controlar las luces, carga el perfil de OpenRGB que eligió el usuario (si lo hay).</summary>
    private async Task RestoreProfileAsync(LightingSettings settings, CancellationToken ct)
    {
        if (_client is null || settings.RestoreProfile is not { } profile || _client.Version < OpenRgbProtocol.ProfilesMinVersion)
            return;
        try
        {
            await _client.LoadProfileAsync(profile, ct);
            logger.LogInformation("Perfil «{Profile}» de OpenRGB cargado al dejar de controlar las luces.", profile);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            logger.LogInformation("No se pudo cargar el perfil de OpenRGB: {Message}", ex.Message);
        }
    }

    private void Disconnect(string? note)
    {
        _client?.Dispose();
        _client = null;
        _devices = [];
        _customMode.Clear();
        _hardwareApplied.Clear();
        _lastSent.Clear();
        _current.Clear();
        _zoneCurrent.Clear();
        _lastSentLeds.Clear();
        _generalColor = null;
        if (note is not null)
            state.PublishLighting(new LightingStatus(false, note, [], state.GetLightingSettings()));
    }
}
