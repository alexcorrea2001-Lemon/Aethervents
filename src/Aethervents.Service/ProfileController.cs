using System.Diagnostics;
using Aethervents.Core;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Profiles;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;

namespace Aethervents.Service;

/// <summary>
/// Perfiles y reglas por juego: guarda los perfiles, mira cada pocos segundos qué programas hay abiertos y aplica el
/// perfil de la regla que manda; al cerrar el juego vuelve a como estaba todo antes. Solo lee nombres de proceso.
/// </summary>
public sealed class ProfileController(ServiceState state, ILogger<ProfileController> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan FanTimeout = TimeSpan.FromSeconds(5);

    // Sin ventiladores disponibles, «Normal» se crea igualmente tras unos 30 s (sin la parte de ventiladores).
    private const int DefaultProfileWaitTicks = 10;

    private readonly JsonSettingsStore<ProfileData> _store =
        new(AetherventsPaths.ProfilesServiceFile, SettingsJson.Default.ProfileData, d => d.Normalize());

    // Una operación cada vez (la vuelta del bucle o una orden por IPC).
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly GameRuleEngine _engine = new();
    private readonly TemperatureRuleEngine _tempEngine = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private ProfileData? _data;
    private GameRule? _activeRule;
    private int _ticks;
    private volatile ProfileStatus _status = new([], [], null, null, "Cargando perfiles...");

    public ProfileStatus GetStatus() => _status;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Fallo en la vuelta de perfiles.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var data = Data();
            _ticks++;
            bool changed = EnsureDefault(data);

            // El motor de juegos se mira siempre (lleva el orden de apertura); el calor manda sobre el juego.
            var (cpu, gpu) = CurrentTemperatures();
            var game = _engine.Step(ProcessNames(), data.Rules);
            var after = _tempEngine.Step(cpu, gpu, data.TemperatureRules, _clock.Elapsed)?.ToActiveRule() ?? game;
            var plan = GameRuleEngine.Plan(_activeRule, after, data.Restore is not null);
            _activeRule = after;

            if (plan.TakeSnapshot)
            {
                data.Restore = Capture(includeFans: true, includeLighting: true);
                changed = true;
            }
            if (plan.ApplyProfileId is { } id && data.Profiles.FirstOrDefault(p => p.Id == id) is { } profile)
            {
                logger.LogInformation("Perfil «{Profile}» puesto por la regla de {Game}.", profile.Name, after!.Name);
                await ApplyAsync(data, profile.Fans, profile.Lighting);
                data.RuleProfileId = profile.Id;
                data.RuleName = after.Name;
                changed = true;
            }
            if (plan.Restore && data.Restore is { } snapshot)
            {
                logger.LogInformation("Sin juegos con regla: se vuelve a como estaba antes de jugar.");
                await ApplyAsync(data, snapshot.Fans, snapshot.Lighting);
                data.Restore = null;
                data.RuleProfileId = null;
                data.RuleName = null;
                changed = true;
            }

            if (changed)
                Save(data);
            else
                Publish(data);
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---------- Órdenes por IPC ----------

    /// <summary>Pone un perfil a mano. Si manda una regla, se queda la foto de antes de jugar para volver al cerrar el juego.</summary>
    public async Task<ProfileStatus> ApplyAsync(string id)
    {
        await _gate.WaitAsync();
        try
        {
            var data = Data();
            var profile = data.Profiles.FirstOrDefault(p => p.Id == id) ?? throw new IpcValidationException("Ese perfil no existe.");
            await ApplyAsync(data, profile.Fans, profile.Lighting);
            data.ManualProfileId = profile.Id;
            data.RuleProfileId = null;
            data.RuleName = null;
            Save(data);
            return _status;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ProfileStatus> SaveAsync(ProfileSaveRequest request)
    {
        await _gate.WaitAsync();
        try
        {
            var data = Data();
            Profile profile;
            if (request.Id is null)
            {
                if (data.Profiles.Count >= ProfileLimits.MaxProfiles)
                    throw new IpcValidationException($"Como mucho puede haber {ProfileLimits.MaxProfiles} perfiles.");
                profile = new Profile { Id = "" };
                data.Profiles.Add(profile);
            }
            else
            {
                profile = data.Profiles.FirstOrDefault(p => p.Id == request.Id) ?? throw new IpcValidationException("Ese perfil no existe.");
            }

            profile.Name = request.Name;
            if (request.Id is null || request.CaptureNow)
            {
                var now = Capture(request.IncludeFans, request.IncludeLighting);
                profile.Fans = now.Fans;
                profile.Lighting = now.Lighting;
            }
            data.Normalize();
            if (request.Id is null)
                data.ManualProfileId = profile.Id;
            Save(data);
            return _status;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ProfileStatus> DeleteAsync(string id)
    {
        await _gate.WaitAsync();
        try
        {
            var data = Data();
            if (data.DeleteProfile(id) is { } error)
                throw new IpcValidationException(error);
            Save(data);
            return _status;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ProfileStatus> SetTemperatureRulesAsync(TemperatureRule[] rules)
    {
        await _gate.WaitAsync();
        try
        {
            if (rules.Length > TemperatureRuleLimits.MaxRules)
                throw new IpcValidationException($"Como mucho puede haber {TemperatureRuleLimits.MaxRules} reglas de temperatura.");
            var data = Data();
            data.TemperatureRules = rules.Where(r => r is not null).Select(r => r.Clone()).ToList();
            data.Normalize();
            Save(data);
            return _status;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ProfileStatus> SetRulesAsync(GameRule[] rules)
    {
        await _gate.WaitAsync();
        try
        {
            if (rules.Length > ProfileLimits.MaxRules)
                throw new IpcValidationException($"Como mucho puede haber {ProfileLimits.MaxRules} reglas.");
            var data = Data();
            data.Rules = rules.Where(r => r is not null).Select(r => r.Clone()).ToList();
            data.Normalize();
            Save(data);
            return _status;
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---------- Ayudas ----------

    private ProfileData Data()
    {
        if (_data is null)
        {
            _data = _store.Load();
            if (_store.LastCorruptBackup is not null)
                logger.LogWarning("Perfiles dañados apartados en {Backup}; se empieza de cero.", _store.LastCorruptBackup);
        }
        return _data;
    }

    /// <summary>Crea «Normal» con lo de ahora si no hay perfiles (en cuanto los ventiladores estén listos).</summary>
    private bool EnsureDefault(ProfileData data)
    {
        if (data.Profiles.Count > 0)
            return false;
        bool fansReady = state.GetFanStatus().Available;
        if (!fansReady && _ticks < DefaultProfileWaitTicks)
            return false;
        var now = Capture(includeFans: true, includeLighting: true);
        data.Profiles.Add(new Profile { Id = "normal", Name = "Normal", Fans = now.Fans, Lighting = now.Lighting });
        data.Normalize();
        data.ManualProfileId = data.Profiles[0].Id;
        logger.LogInformation("Creado el perfil «Normal» con lo de ahora.");
        return true;
    }

    private ProfileSnapshot Capture(bool includeFans, bool includeLighting)
    {
        var fans = state.GetFanStatus();
        return new ProfileSnapshot
        {
            Fans = includeFans && fans.Available ? new ProfileFans { CurveId = fans.ActiveCurveId } : null,
            Lighting = includeLighting ? state.GetLightingSettings() : null,
        };
    }

    /// <summary>Pone el modo de ventiladores y las luces (la parte en null no se toca). Las protecciones siguen en el controlador.</summary>
    private async Task ApplyAsync(ProfileData data, ProfileFans? fans, LightingSettings? lighting)
    {
        var fanStatus = state.GetFanStatus();
        if (fanStatus.Available && fanStatus.Curves is { } curves)
        {
            data.DropMissingCurves(curves.Select(c => c.Id));
            // La parte de ventiladores puede haber pasado a «no cambiar» si su curva ya no existe.
            if (fans?.CurveId is { } curveId && curves.All(c => c.Id != curveId))
                fans = null;
        }

        if (fans is not null)
        {
            if (!fanStatus.Available)
            {
                logger.LogWarning("No se cambia el modo de ventiladores: no están disponibles.");
            }
            else
            {
                string? curveId = fans.CurveId;
                var command = state.RunFanCommandAsync(f => f.SetActiveCurve(new FanActiveCurveRequest(curveId)));
                if (await Task.WhenAny(command, Task.Delay(FanTimeout)) != command)
                    logger.LogWarning("El cambio de modo de ventiladores no respondió a tiempo.");
                else if (await command is { } error)
                    logger.LogWarning("No se pudo cambiar el modo de ventiladores: {Error}", error);
            }
        }

        if (lighting is not null)
            state.UpdateLightingSettings(lighting.Clone());
    }

    private (float? Cpu, float? Gpu) CurrentTemperatures()
    {
        if (state.GetSnapshot() is not { } snapshot)
            return (null, null);
        var summary = SensorSummary.From(snapshot);
        return (summary.Cpu?.Temperature?.Value, summary.Gpu?.Temperature?.Value);
    }

    private static List<string> ProcessNames()
    {
        var names = new List<string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    names.Add(process.ProcessName);
                }
                catch (InvalidOperationException)
                {
                    // El proceso se cerró mientras se leía la lista.
                }
            }
        }
        return names;
    }

    private void Save(ProfileData data)
    {
        try
        {
            _store.Save(data);
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "No se pudieron guardar los perfiles.");
        }
        Publish(data);
    }

    private void Publish(ProfileData data)
    {
        string? inUse = data.RuleProfileId ?? data.ManualProfileId;
        _status = new ProfileStatus(
            data.Profiles.Select(p => p.Clone()).ToArray(),
            data.Rules.Select(r => r.Clone()).ToArray(),
            inUse,
            data.RuleProfileId is null ? null : data.RuleName,
            data.RuleProfileId is null ? null : $"Perfil puesto por la regla de {data.RuleName}",
            data.TemperatureRules.Select(r => r.Clone()).ToArray());
    }
}
