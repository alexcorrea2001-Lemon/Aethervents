using System.Collections.Concurrent;
using System.Reflection;
using Aethervents.Core.Fans;
using Aethervents.Core;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;

namespace Aethervents.Service;

/// <summary>Estado en memoria del servicio: versión, ajustes vigentes y última lectura de sensores.</summary>
public sealed class ServiceState
{
    private readonly JsonSettingsStore<ServiceSettings> _store;
    private readonly Lock _lock = new();
    private ServiceSettings _settings;

    // Sensores: los escribe HardwareMonitor y los leen las solicitudes IPC.
    private readonly Lock _sensorLock = new();
    private readonly SensorHistoryBuffer _history = new(TimeSpan.FromMinutes(10));

    // Historial largo (D1): un resumen por minuto en disco, protegido por su propio cerrojo.
    private readonly Lock _longLock = new();
    private readonly MinuteAggregator _minutes = new();
    private readonly HistoryStore _longHistory = new(AetherventsPaths.HistoryFolder);
    private DateTimeOffset _lastPrune = DateTimeOffset.MinValue;
    private readonly ILogger<ServiceState> _logger;

    // Actividad (D3): sucesos que el usuario puede ver en Ajustes.
    private readonly Lock _activityLock = new();
    private readonly JsonSettingsStore<Aethervents.Core.Diagnostics.ActivityLog> _activityStore =
        new(AetherventsPaths.ActivityFile, SettingsJson.Default.ActivityLog, l => l.Normalize());
    private Aethervents.Core.Diagnostics.ActivityLog? _activity;
    private SensorSnapshot? _snapshot;
    private bool _hardwareReady;
    private string? _hardwareNote = "Buscando el hardware…";

    // Ventiladores: las órdenes llegan por IPC y las ejecuta el hilo del hardware.
    private readonly ConcurrentQueue<(Func<FanController, string?> Action, TaskCompletionSource<string?> Done)> _fanCommands = new();
    private readonly SemaphoreSlim _wake = new(0);
    private FanStatus _fanStatus = FanStatus.Unavailable("Abriendo el hardware...");

    public ServiceState(JsonSettingsStore<ServiceSettings> store, ILogger<ServiceState> logger)
    {
        _store = store;
        _logger = logger;
        _settings = store.Load();
        if (store.LastCorruptBackup is not null)
            logger.LogWarning("Ajustes dañados apartados en {Backup}; se usan los predeterminados.", store.LastCorruptBackup);
    }

    public DateTimeOffset StartedAtUtc { get; } = DateTimeOffset.UtcNow;

    public string Version { get; } = ReadVersion();

    public ServiceStatus GetStatus()
    {
        lock (_sensorLock)
            return new(Version, StartedAtUtc, _hardwareReady, _hardwareNote, _memoryMb, _cpuPercent, _coreSeconds, _allSeconds);
    }

    private double? _coreSeconds;
    private double? _allSeconds;

    /// <summary>Lo que tardó en encontrar el hardware al arrancar (procesador y gráfica; todo).</summary>
    public void SetStartupTimes(double? coreSeconds, double? allSeconds)
    {
        lock (_sensorLock)
        {
            _coreSeconds = coreSeconds;
            _allSeconds = allSeconds;
        }
    }

    private double? _memoryMb;
    private double? _cpuPercent;

    /// <summary>Último consumo medido por <see cref="UsageMonitor"/>.</summary>
    public void SetUsage(double? memoryMb, double? cpuPercent)
    {
        lock (_sensorLock)
        {
            _memoryMb = memoryMb;
            _cpuPercent = cpuPercent;
        }
    }

    public void SetHardware(bool ready, string? note)
    {
        lock (_sensorLock)
        {
            _hardwareReady = ready;
            _hardwareNote = note;
        }
    }

    public void Publish(SensorSnapshot snapshot)
    {
        SaveMinute(snapshot);
        lock (_sensorLock)
        {
            _snapshot = snapshot;
            _history.Add(snapshot);
        }
    }

    /// <summary>Última lectura, o null si todavía no hay ninguna.</summary>
    public SensorSnapshot? GetSnapshot()
    {
        lock (_sensorLock)
            return _snapshot;
    }

    public SensorHistory GetHistory(SensorHistoryRequest request)
    {
        if (request.Seconds <= _history.WindowSeconds)
        {
            lock (_sensorLock)
                return _history.Get(request);
        }

        // Más de 10 minutos: del disco, por tramos (como mucho los días que se guardan).
        int maxSeconds = GetSettings().HistoryRetentionDays * 86400;
        int seconds = Math.Min(request.Seconds, maxSeconds);
        var now = DateTimeOffset.UtcNow;
        var to = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero);
        // Sin cerrojo: leer varios días tarda, y el hilo que controla los ventiladores no debe esperar a una gráfica.
        return _longHistory.Query(request.SensorIds, to.AddSeconds(-seconds), to, HistoryStore.BucketSeconds(seconds));
    }

    /// <summary>Apunta un suceso en la lista «Actividad» y lo guarda en disco.</summary>
    public void LogActivity(string text)
    {
        lock (_activityLock)
        {
            _activity ??= _activityStore.Load();
            if (!_activity.Add(text, DateTimeOffset.UtcNow))
                return;
            try
            {
                _activityStore.Save(_activity);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("No se pudo guardar la actividad: {Reason}", ex.Message);
            }
        }
    }

    public Aethervents.Core.Diagnostics.ActivityLog GetActivity()
    {
        lock (_activityLock)
        {
            _activity ??= _activityStore.Load();
            return new Aethervents.Core.Diagnostics.ActivityLog { Entries = [.. _activity.Entries] };
        }
    }

    /// <summary>Junta la lectura en su minuto y, al acabar cada minuto, lo guarda en disco.</summary>
    private void SaveMinute(SensorSnapshot snapshot)
    {
        lock (_longLock)
        {
            if (_minutes.Add(snapshot) is not { } record)
                return;
            try
            {
                _longHistory.Append(record);
                if (DateTimeOffset.UtcNow - _lastPrune > TimeSpan.FromHours(1))
                {
                    _lastPrune = DateTimeOffset.UtcNow;
                    _longHistory.Prune(DateTimeOffset.UtcNow, GetSettings().HistoryRetentionDays);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("No se pudo guardar el historial: {Reason}", ex.Message);
            }
        }
    }

    public FanStatus GetFanStatus()
    {
        lock (_sensorLock)
            return _fanStatus;
    }

    public void PublishFans(FanStatus status)
    {
        lock (_sensorLock)
            _fanStatus = status;
    }

    /// <summary>Encola una orden de ventiladores y despierta al hilo del hardware. Devuelve un error o null.</summary>
    public Task<string?> RunFanCommandAsync(Func<FanController, string?> action)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _fanCommands.Enqueue((action, done));
        _wake.Release();
        return done.Task;
    }

    public bool TryDequeueFanCommand(out (Func<FanController, string?> Action, TaskCompletionSource<string?> Done) command) =>
        _fanCommands.TryDequeue(out command);

    /// <summary>Espera hasta el siguiente ciclo o hasta que llegue una orden. Devuelve true si llegó una orden.</summary>
    public Task<bool> WaitForCommandAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _wake.WaitAsync(timeout, cancellationToken);

    /// <summary>Lo justo para los avisos y el icono de la bandeja.</summary>
    public Aethervents.Core.Alerts.WatchStatus GetWatch()
    {
        SensorSnapshot? snapshot;
        FanStatus fans;
        lock (_sensorLock)
            (snapshot, fans) = (_snapshot, _fanStatus);
        return Aethervents.Core.Alerts.WatchStatus.From(snapshot, fans);
    }

    // ---------- Iluminación ----------

    private readonly JsonSettingsStore<LightingSettings> _lightingStore =
        new(AetherventsPaths.LightingServiceFile, SettingsJson.Default.LightingSettings, l => l.Normalize());
    private readonly SemaphoreSlim _lightingWake = new(0);
    private LightingSettings? _lighting;
    private LightingStatus? _lightingStatus;
    private volatile bool _lightingRescan;

    public LightingSettings GetLightingSettings()
    {
        lock (_lock)
            return (_lighting ??= _lightingStore.Load()).Clone();
    }

    /// <summary>Aplica y guarda los ajustes de iluminación, y despierta al controlador.</summary>
    public LightingSettings UpdateLightingSettings(LightingSettings incoming)
    {
        var next = incoming.Clone();
        next.Normalize();
        lock (_lock)
        {
            _lightingStore.Save(next);
            _lighting = next;
        }
        _lightingWake.Release();
        return next.Clone();
    }

    public LightingStatus GetLightingStatus()
    {
        lock (_sensorLock)
            return _lightingStatus ?? new LightingStatus(false, "Iniciando la iluminación...", [], GetLightingSettings());
    }

    public void PublishLighting(LightingStatus status)
    {
        lock (_sensorLock)
            _lightingStatus = status;
    }

    /// <summary>Pide volver a leer la lista de dispositivos de OpenRGB.</summary>
    public void RequestLightingRescan()
    {
        _lightingRescan = true;
        _lightingWake.Release();
    }

    public bool TakeLightingRescan()
    {
        bool value = _lightingRescan;
        _lightingRescan = false;
        return value;
    }

    /// <summary>Espera el siguiente paso del efecto o un cambio de ajustes.</summary>
    public Task<bool> WaitForLightingAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _lightingWake.WaitAsync(timeout, cancellationToken);

    public ServiceSettings GetSettings()
    {
        lock (_lock)
            return Copy(_settings);
    }

    /// <summary>Aplica y guarda los ajustes. Devuelve los valores finales tras corregir rangos.</summary>
    public ServiceSettings UpdateSettings(ServiceSettings incoming)
    {
        var next = Copy(incoming);
        next.Normalize();
        lock (_lock)
        {
            _store.Save(next);
            _settings = next;
            return Copy(next);
        }
    }

    private static ServiceSettings Copy(ServiceSettings s) => new()
    {
        SensorIntervalMs = s.SensorIntervalMs,
        HistoryRetentionDays = s.HistoryRetentionDays,
        LightsAlert = s.LightsAlert,
    };

    private static string ReadVersion()
    {
        var info = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = info.IndexOf('+');
        return plus >= 0 ? info[..plus] : info;
    }
}
