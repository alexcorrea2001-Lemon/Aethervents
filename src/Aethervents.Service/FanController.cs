using Aethervents.Core;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>
/// Control de los ventiladores de la placa (chip Super I/O). Solo se usa desde el hilo de
/// <see cref="HardwareMonitor"/>: nunca se lee y escribe el chip a la vez desde dos sitios.
/// Las decisiones de seguridad están en <see cref="FanChannelLogic"/>; aquí solo se aplican.
/// También controla los ventiladores de las gráficas NVIDIA: en Auto siguen la temperatura de la GPU,
/// nunca bajan del 20 % (sin el modo 0 RPM) y en BIOS recuperan el control de fábrica de la gráfica.
/// </summary>
/// <param name="activity">Apunta sucesos en la lista «Actividad» (D3).</param>
/// <param name="store">Dónde se guardan bombas, curvas y modos. Por defecto, %ProgramData%\Aethervents\fans.json.</param>
/// <param name="clock">Hora actual. Las pruebas la avanzan a mano.</param>
public sealed class FanController(ILogger logger, Action<string>? activity = null,
    JsonSettingsStore<FanServiceData>? store = null, Func<DateTimeOffset>? clock = null)
{
    /// <summary>Un canal: su acceso al hardware y sus reglas.</summary>
    private sealed class Channel(IFanPort port, FanChannelLogic logic, bool isGpu)
    {
        public IFanPort Port { get; } = port;
        public bool IsGpu { get; } = isGpu;
        public FanChannelLogic Logic { get; } = logic;
        public CurveFollower Follower { get; } = new();
    }

    private readonly List<Channel> _channels = [];
    private readonly ThermalGuard _thermal = new();
    private bool _lastOverride;
    private bool _lastSensorsLost;
    private readonly Dictionary<string, string?> _lastWarnings = new(StringComparer.Ordinal);
    private readonly JsonSettingsStore<FanServiceData> _store = store ??
        new(AetherventsPaths.FanServiceFile, SettingsJson.Default.FanServiceData, d => d.Normalize());
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private FanServiceData _data = new();
    private string? _note;
    private float? _cpuTemp;
    private float? _gpuTemp;

    public void Discover(Computer computer) => Discover(LhmFanPort.From(computer));

    /// <summary>Da de alta los canales (ya ordenados: placa, líquidas, gráficas) y recupera lo guardado.</summary>
    public void Discover(IEnumerable<IFanPort> ports)
    {
        _data = _store.Load();
        var known = _data.PumpControlIds.ToHashSet(StringComparer.Ordinal);
        var notPumps = _data.NotPumpControlIds.ToHashSet(StringComparer.Ordinal);

        foreach (var port in ports)
        {
            bool isGpu = FanChips.IsGpu(port.ChipType);
            string id = port.ControlId;
            // Bomba conocida: la detectada antes por sus RPM o la que se llama «Pump».
            bool notPump = notPumps.Contains(id);
            bool pump = !isGpu && !notPump && (known.Contains(id) || FanChips.IsPumpName(port.Name));
            var logic = new FanChannelLogic(id, knownPump: pump, canBePump: !isGpu, notPump: notPump);
            var channel = new Channel(port, logic, isGpu);
            if (_data.Channels.TryGetValue(id, out var saved))
                channel.Logic.Restore(saved.Mode, saved.ManualDuty, saved.CurveId);
            _channels.Add(channel);
        }

        _note = _channels.Count == 0
            ? "No hay ventiladores controlables: sin el chip de la placa (PawnIO) no se pueden controlar."
            : null;
        if (_channels.Count > 0 && !_channels.Any(c => !c.IsGpu))
            logger.LogWarning("Solo hay ventiladores de la gráfica: falta el chip de la placa (PawnIO).");
        logger.LogInformation("Control de ventiladores: {Count} canales, modo general {Curve}.",
            _channels.Count, _data.ActiveCurveId ?? "BIOS");
    }

    /// <summary>Un ciclo: aplica las reglas de seguridad y las órdenes del usuario a cada canal.</summary>
    public void Tick(SensorSnapshot snapshot)
    {
        var now = _now();
        // Si el hardware deja de leerse, la última temperatura no vale para siempre: pasado un rato es como no tenerla.
        if (now - snapshot.TakenAtUtc > TimeSpan.FromMilliseconds(snapshot.IntervalMs) + TimeSpan.FromSeconds(FanLimits.SensorLossSeconds))
            snapshot = SensorSnapshot.Empty;
        var temperatures = FanTemperatures.From(snapshot);
        float? cpu = temperatures.Cpu, gpu = temperatures.Gpu;
        _thermal.Update(now, cpu, gpu);
        _cpuTemp = cpu;
        _gpuTemp = gpu;

        bool pumpsChanged = SyncGroups();
        foreach (var channel in _channels)
        {
            var curve = CurveOf(channel);
            var decision = channel.Logic.Evaluate(now, Rpm(channel), Duty(channel), _thermal.Override, _thermal.SensorsLost,
                CurveDuty(channel, curve, now, temperatures), FanCurves.FallStep(curve?.Fall ?? FanFallSpeed.Normal));
            Execute(channel, decision);

            if (channel.Logic.PumpJustDetected && !_data.PumpControlIds.Contains(channel.Logic.ControlId))
            {
                _data.PumpControlIds.Add(channel.Logic.ControlId);
                _data.NotPumpControlIds.Remove(channel.Logic.ControlId);
                pumpsChanged = true;
                logger.LogWarning("Canal {Name} reconocido como bomba: {Reason}", channel.Port.Name, channel.Logic.LockReason);
                activity?.Invoke($"«{channel.Port.Name}» se reconoce como bomba y queda protegido.");
            }
        }

        ReportChanges();

        // Si la seguridad devuelve a la BIOS un ventilador de un grupo, todo el grupo pasa a la BIOS.
        foreach (var member in Members())
        {
            if (member.Channel.Logic is { Mode: FanMode.Bios, Warning: { } warning }
                && member.Leader.Logic.Mode != FanMode.Bios)
                member.Leader.Logic.ForceBios(warning);
        }

        // Un canal que la seguridad ha devuelto a la BIOS (se paró) se guarda así.
        pumpsChanged |= SyncChannelConfig();
        if (pumpsChanged)
            Save();
    }

    /// <summary>La curva que sigue un canal: la suya (modo Curva) o la del modo general (Auto). Null si manda la BIOS o es manual.</summary>
    private FanCurveDef? CurveOf(Channel channel) => _data.FindCurve(channel.Logic.Mode switch
    {
        FanMode.Curve => channel.Logic.CurveId,
        FanMode.Auto => _data.ActiveCurveId,
        _ => null,
    });

    /// <summary>Porcentaje de esa curva con la temperatura que toque a ese ventilador, o null si no hay curva o temperatura.</summary>
    private float? CurveDuty(Channel channel, FanCurveDef? curve, DateTimeOffset now, FanTemperatures temperatures)
    {
        if (curve is null)
        {
            channel.Follower.Reset();
            return null;
        }
        return channel.Follower.Duty(now, curve, _data.FindCurve, temperatures, channel.IsGpu);
    }

    /// <summary>Canales unidos con su líder (solo los que existen).</summary>
    private IEnumerable<(Channel Channel, Channel Leader)> Members()
    {
        foreach (var (memberId, leaderId) in _data.Groups)
            if (Find(memberId) is { } member && Find(leaderId) is { } leader)
                yield return (member, leader);
    }

    /// <summary>
    /// Copia el modo del líder a sus unidos y deshace los grupos con algún canal bloqueado.
    /// Devuelve true si cambió algo que haya que guardar.
    /// </summary>
    private bool SyncGroups()
    {
        bool changed = false;
        foreach (var (memberId, leaderId) in _data.Groups.ToArray())
        {
            if (Find(memberId)?.Logic.IsLocked == true || Find(leaderId)?.Logic.IsLocked == true)
            {
                _data.Groups.Remove(memberId);
                changed = true;
            }
        }
        foreach (var (member, leader) in Members())
        {
            var m = member.Logic;
            var l = leader.Logic;
            if (m.Mode != l.Mode || m.ManualDuty != l.ManualDuty || m.CurveId != l.CurveId)
                m.TrySetMode(l.Mode, l.ManualDuty, l.CurveId);
        }
        return changed;
    }

    private string LeaderOf(string controlId) =>
        _data.Groups.TryGetValue(controlId, out var leader) ? leader : controlId;

    private IEnumerable<Channel> GroupOf(Channel leader) =>
        _data.Groups.Where(g => g.Value == leader.Logic.ControlId)
            .Select(g => Find(g.Key))
            .OfType<Channel>()
            .Prepend(leader);

    public string? Join(FanJoinRequest request)
    {
        if (Find(request.MemberId) is null)
            return "Ese ventilador no existe.";

        if (request.LeaderId is null)
        {
            if (_data.Groups.Remove(request.MemberId))
                Save();
            return null;
        }

        var candidates = _channels.ToDictionary(
            c => c.Logic.ControlId,
            c => new FanGroupCandidate(c.Logic.ControlId, c.Port.ChipId, c.Logic.IsLocked));
        var error = FanGroupRules.Validate(request.MemberId, request.LeaderId, _data.Groups, candidates);
        if (error is not null)
            return error;

        _data.Groups[request.MemberId] = request.LeaderId;
        SyncGroups();
        SyncChannelConfig();
        Save();
        logger.LogInformation("Ventilador {Member} unido a {Leader}.", request.MemberId, request.LeaderId);
        return null;
    }

    /// <summary>Crea (sin id) o cambia una curva del usuario. Devuelve un error o null.</summary>
    public string? SaveCurve(FanCurveSaveRequest request, out string? id)
    {
        id = null;
        var curve = request.Curve;
        if (curve is null || !Enum.IsDefined(curve.Source))
            return "Curva no válida.";
        if (!string.IsNullOrEmpty(curve.Id) && FanCurves.IsBuiltIn(curve.Id))
            return "Las curvas de serie no se pueden cambiar: duplícala para crear la tuya.";
        var points = FanCurves.Validate(curve.Points, out var error);
        if (points is null)
            return error;

        int index = string.IsNullOrEmpty(curve.Id) ? -1 : _data.Curves.FindIndex(c => c.Id == curve.Id);
        if (index < 0 && _data.Curves.Count >= FanServiceData.MaxUserCurves)
            return $"Como mucho {FanServiceData.MaxUserCurves} curvas propias.";

        id = index >= 0 ? curve.Id : "u-" + Guid.NewGuid().ToString("N")[..8];
        var clean = FanCurves.Clean(curve with { Id = id, Points = points });
        if (FanCurves.MixError(clean, [.. FanCurves.BuiltIns, .. _data.Curves]) is { } mixError)
        {
            id = null;
            return mixError;
        }
        if (index >= 0)
            _data.Curves[index] = clean;
        else
            _data.Curves.Add(clean);
        Save();
        return null;
    }

    /// <summary>
    /// Borra una curva del usuario. Los ventiladores que la seguían pasan al modo general;
    /// si era la del modo general, el modo general pasa a BIOS (lo más seguro: manda la placa).
    /// </summary>
    public string? DeleteCurve(FanCurveDeleteRequest request)
    {
        if (FanCurves.IsBuiltIn(request.Id))
            return "Las curvas de serie no se pueden borrar.";
        if (FanCurves.MixUsing(request.Id, _data.Curves) is { } mix)
            return $"Esta curva se usa en la mezcla «{mix.Name}»: quítala de ahí primero.";
        int index = _data.Curves.FindIndex(c => c.Id == request.Id);
        if (index < 0)
            return "Esa curva no existe.";
        var followers = _channels.Where(c => c.Logic.Mode == FanMode.Curve && c.Logic.CurveId == request.Id).ToArray();
        _deleted = new DeletedCurve(_data.Curves[index], index, _data.ActiveCurveId == request.Id, followers);
        _data.Curves.RemoveAt(index);
        if (_data.ActiveCurveId == request.Id)
            _data.ActiveCurveId = null;
        foreach (var channel in followers)
            channel.Logic.TrySetMode(FanMode.Auto);
        SyncGroups();
        SyncChannelConfig();
        Save();
        return null;
    }

    private sealed record DeletedCurve(FanCurveDef Curve, int Index, bool WasActive, Channel[] Followers);

    /// <summary>La última curva borrada, para «Deshacer». Solo en memoria.</summary>
    private DeletedCurve? _deleted;

    /// <summary>Deshace el borrado: vuelve la curva, y la siguen los ventiladores que no se hayan cambiado después.</summary>
    public string? RestoreCurve(FanCurveDeleteRequest request)
    {
        if (_deleted is not { } deleted || deleted.Curve.Id != request.Id)
            return "Esa curva ya no se puede recuperar.";
        if (_data.Curves.Count >= FanServiceData.MaxUserCurves)
            return $"Como mucho {FanServiceData.MaxUserCurves} curvas propias.";
        var curve = deleted.Curve;
        if (FanCurves.MixError(curve, [.. FanCurves.BuiltIns, .. _data.Curves]) is { } error)
            return error;

        _deleted = null;
        _data.Curves.Insert(Math.Min(deleted.Index, _data.Curves.Count), curve);
        if (deleted.WasActive && _data.ActiveCurveId is null)
            _data.ActiveCurveId = curve.Id;
        foreach (var channel in deleted.Followers.Where(c => c.Logic.Mode == FanMode.Auto))
            channel.Logic.TrySetMode(FanMode.Curve, null, curve.Id);
        SyncGroups();
        SyncChannelConfig();
        Save();
        return null;
    }

    /// <summary>Curvas, modos y grupos para la copia de ajustes. Sin las bombas: eso lo decide cada equipo.</summary>
    public FanServiceData GetBackup() => new()
    {
        ActiveCurveId = _data.ActiveCurveId,
        Curves = [.. _data.Curves],
        Channels = new(_data.Channels),
        Groups = new(_data.Groups),
    };

    /// <summary>Sustituye curvas, modos y grupos por los de una copia. Las bombas protegidas de este equipo no cambian.</summary>
    public void RestoreBackup(FanServiceData backup)
    {
        _data = new FanServiceData
        {
            PumpControlIds = _data.PumpControlIds,
            NotPumpControlIds = _data.NotPumpControlIds,
            ActiveCurveId = backup.ActiveCurveId,
            Curves = [.. backup.Curves],
            Channels = new(backup.Channels),
            Groups = new(backup.Groups),
        };
        _data.Normalize();
        _deleted = null;
        foreach (var channel in _channels)
        {
            channel.Follower.Reset();
            // Los que no aparecen siguen el modo general, como al arrancar. Una bomba bloqueada no acepta más que BIOS.
            var config = _data.Channels.GetValueOrDefault(channel.Logic.ControlId) ?? new FanChannelConfig(FanMode.Auto, 60f, null);
            channel.Logic.TrySetMode(config.Mode, config.ManualDuty, config.CurveId);
        }
        SyncGroups();
        SyncChannelConfig();
        Save();
        activity?.Invoke("Se han recuperado las curvas y los modos de una copia.");
    }

    private void Save()
    {
        try
        {
            _store.Save(_data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "No se pudo guardar la configuración de ventiladores.");
        }
    }

    /// <summary>Copia el modo de cada canal a los datos guardados. Devuelve true si algo cambió.</summary>
    private bool SyncChannelConfig()
    {
        bool changed = false;
        foreach (var channel in _channels)
        {
            var logic = channel.Logic;
            var config = new FanChannelConfig(logic.Mode, logic.ManualDuty, logic.CurveId);
            bool isDefault = logic.Mode == FanMode.Auto && logic.ManualDuty == 60f;
            if (isDefault)
            {
                changed |= _data.Channels.Remove(logic.ControlId);
            }
            else if (!_data.Channels.TryGetValue(logic.ControlId, out var saved) || saved != config)
            {
                _data.Channels[logic.ControlId] = config;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Apunta en «Actividad» lo que cambia: calor, sensores perdidos y avisos de cada canal.</summary>
    private void ReportChanges()
    {
        if (activity is null)
            return;
        if (_thermal.Override != _lastOverride)
        {
            _lastOverride = _thermal.Override;
            activity(_lastOverride
                ? "Mucho calor: los ventiladores en manual suben al 100 %."
                : "La temperatura ha bajado: los ventiladores vuelven a lo que tenían.");
        }
        if (_thermal.SensorsLost != _lastSensorsLost)
        {
            _lastSensorsLost = _thermal.SensorsLost;
            activity(_lastSensorsLost
                ? "No llegan las temperaturas: los ventiladores van a lo seguro."
                : "Las temperaturas vuelven a llegar.");
        }
        foreach (var channel in _channels)
        {
            string? warning = channel.Logic.Warning;
            _lastWarnings.TryGetValue(channel.Logic.ControlId, out var previous);
            if (warning == previous)
                continue;
            _lastWarnings[channel.Logic.ControlId] = warning;
            if (warning is not null)
                activity($"«{channel.Port.Name}»: {warning}");
        }
    }

    /// <summary>Modo general: la curva que siguen los ventiladores en Auto, o null para BIOS.</summary>
    public string? SetActiveCurve(FanActiveCurveRequest request)
    {
        if (request.CurveId is not null && _data.FindCurve(request.CurveId) is null)
            return "Esa curva no existe.";
        _data.ActiveCurveId = request.CurveId;
        Save();
        logger.LogInformation("Modo general de ventiladores: {Curve}.", request.CurveId ?? "BIOS");
        activity?.Invoke($"Modo general de ventiladores: {(request.CurveId is null ? "BIOS" : _data.FindCurve(request.CurveId)?.Name ?? request.CurveId)}.");
        return null;
    }

    /// <summary>Cambia el modo de un canal. Si está unido, se cambia el de su grupo entero.</summary>
    public string? SetMode(FanSetRequest request)
    {
        if (Find(LeaderOf(request.ControlId)) is not { } leader)
            return "Ese ventilador no existe.";
        // Sin RPM no se puede reconocer una bomba ni ver si el ventilador se para.
        if (request.Mode != FanMode.Bios && Rpm(leader) is null)
            return "Este canal no tiene lectura de RPM: no se puede controlar con seguridad.";

        if (request.Mode == FanMode.Curve && _data.FindCurve(request.CurveId) is null)
            return "Esa curva no existe.";

        var error = leader.Logic.TrySetMode(request.Mode, request.Duty, request.CurveId);
        if (error is null)
        {
            SyncGroups();
            if (SyncChannelConfig())
                Save();
        }
        return error;
    }

    public string? Identify(FanIdentifyRequest request)
    {
        if (Find(LeaderOf(request.ControlId)) is not { } leader)
            return "Ese ventilador no existe.";
        var now = _now();
        string? error = null;
        foreach (var channel in GroupOf(leader))
            error ??= channel.Logic.TryIdentify(now);
        return error;
    }

    /// <summary>«No es una bomba»: desbloquea el canal (si no gira como una bomba) y lo recuerda.</summary>
    public string? UnlockPump(FanUnlockPumpRequest request)
    {
        if (Find(request.ControlId) is not { } channel)
            return "Ese ventilador no existe.";
        if (!channel.Logic.IsLocked)
            return null;
        if (channel.Logic.UnlockPump(Rpm(channel)) is { } error)
            return error;
        _data.PumpControlIds.Remove(channel.Logic.ControlId);
        if (!_data.NotPumpControlIds.Contains(channel.Logic.ControlId))
            _data.NotPumpControlIds.Add(channel.Logic.ControlId);
        logger.LogWarning("El usuario indicó que {Name} no es una bomba: desbloqueado.", channel.Port.Name);
        activity?.Invoke($"«{channel.Port.Name}» desbloqueado: se indicó que no es una bomba.");
        SyncChannelConfig();
        Save();
        return null;
    }

    /// <summary>«Devolver todo a la BIOS»: modo general en BIOS y cada canal en Auto (que entonces no hace nada).</summary>
    public void ReleaseAll()
    {
        _data.ActiveCurveId = null;
        foreach (var channel in _channels)
            channel.Logic.TrySetMode(FanMode.Auto);
        SyncChannelConfig();
        Save();
    }

    /// <summary>Al parar: devolver a la BIOS todo lo que se haya tocado.</summary>
    public void Shutdown()
    {
        foreach (var channel in _channels)
            Execute(channel, channel.Logic.Shutdown());
    }

    public FanStatus GetStatus()
    {
        if (_note is not null)
            return FanStatus.Unavailable(_note);

        var now = _now();
        var channels = _channels
            .Select(c => new FanChannelInfo(
                c.Logic.ControlId,
                c.Port.FanId,
                c.Port.FanName ?? c.Port.Name,
                c.Logic.Mode,
                c.Logic.ManualDuty,
                SensorRules.Sanitize(SensorKind.Control, c.Port.Duty),
                Rpm(c),
                c.Logic.LockReason,
                c.Logic.IdentifySecondsLeft(now),
                c.Logic.Warning ?? c.Follower.Warning,
                c.Logic.Target,
                c.IsGpu,
                c.Logic.EverSpun,
                _data.Groups.GetValueOrDefault(c.Logic.ControlId),
                c.Port.ChipId,
                c.Logic.CurveId))
            .ToArray();
        var curves = FanCurves.BuiltIns.Concat(_data.Curves).ToArray();
        return new FanStatus(true, null, _thermal.Override, _thermal.SensorsLost, channels,
            _data.ActiveCurveId, curves, _cpuTemp, _gpuTemp);
    }

    private Channel? Find(string controlId) =>
        _channels.FirstOrDefault(c => c.Logic.ControlId == controlId);

    private static float? Rpm(Channel channel) =>
        channel.Port.FanId is null ? null : SensorRules.Sanitize(SensorKind.Fan, channel.Port.Rpm);

    private static float? Duty(Channel channel) =>
        SensorRules.Sanitize(SensorKind.Control, channel.Port.Duty);

    private void Execute(Channel channel, FanDecision decision)
    {
        try
        {
            switch (decision.Action)
            {
                case FanAction.SetSoftware:
                    channel.Port.SetSoftware(decision.Duty);
                    break;
                case FanAction.SetDefault:
                    channel.Port.SetDefault();
                    break;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fallo al escribir en el canal {Name}; se intenta devolver a la BIOS.", channel.Port.Name);
            try
            {
                channel.Port.SetDefault();
            }
            catch
            {
                // Se ha intentado; LibreHardwareMonitor también lo restaura al cerrar.
            }
        }
    }
}
