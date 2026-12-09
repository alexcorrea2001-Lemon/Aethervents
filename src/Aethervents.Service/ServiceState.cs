using System.Reflection;
using Aethervents.Core.Ipc;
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
    private SensorSnapshot? _snapshot;
    private bool _hardwareReady;
    private string? _hardwareNote = "Abriendo el hardware...";

    public ServiceState(JsonSettingsStore<ServiceSettings> store, ILogger<ServiceState> logger)
    {
        _store = store;
        _settings = store.Load();
        if (store.LastCorruptBackup is not null)
            logger.LogWarning("Ajustes dañados apartados en {Backup}; se usan los predeterminados.", store.LastCorruptBackup);
    }

    public DateTimeOffset StartedAtUtc { get; } = DateTimeOffset.UtcNow;

    public string Version { get; } = ReadVersion();

    public ServiceStatus GetStatus()
    {
        lock (_sensorLock)
            return new(Version, StartedAtUtc, _hardwareReady, _hardwareNote);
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
        lock (_sensorLock)
            return _history.Get(request);
    }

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
    };

    private static string ReadVersion()
    {
        var info = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = info.IndexOf('+');
        return plus >= 0 ? info[..plus] : info;
    }
}
