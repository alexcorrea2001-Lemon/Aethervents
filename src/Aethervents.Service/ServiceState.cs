using System.Reflection;
using Aethervents.Core.Ipc;
using Aethervents.Core.Settings;

namespace Aethervents.Service;

/// <summary>Estado en memoria del servicio: versión, hora de arranque y ajustes vigentes.</summary>
public sealed class ServiceState
{
    private readonly JsonSettingsStore<ServiceSettings> _store;
    private readonly Lock _lock = new();
    private ServiceSettings _settings;

    public ServiceState(JsonSettingsStore<ServiceSettings> store, ILogger<ServiceState> logger)
    {
        _store = store;
        _settings = store.Load();
        if (store.LastCorruptBackup is not null)
            logger.LogWarning("Ajustes dañados apartados en {Backup}; se usan los predeterminados.", store.LastCorruptBackup);
    }

    public DateTimeOffset StartedAtUtc { get; } = DateTimeOffset.UtcNow;

    public string Version { get; } = ReadVersion();

    public ServiceStatus GetStatus() => new(Version, StartedAtUtc, HardwareReady: false);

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
