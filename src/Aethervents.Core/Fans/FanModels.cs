namespace Aethervents.Core.Fans;

/// <summary>Quién manda en un canal de ventilador.</summary>
public enum FanMode
{
    /// <summary>La BIOS (valor inicial: Aethervents no toca el canal).</summary>
    Bios,
    /// <summary>Porcentaje fijo elegido por el usuario.</summary>
    Manual,
    /// <summary>Sigue el modo general (Silencioso, Equilibrado...). Con el modo general en BIOS, manda la BIOS.</summary>
    Auto,
    /// <summary>Sigue una curva concreta de la biblioteca, sea cual sea el modo general.</summary>
    Curve,
}

/// <summary>Límites de seguridad del control de ventiladores.</summary>
public static class FanLimits
{
    /// <summary>
    /// Mínimo que se puede pedir. Algunos ventiladores se paran por debajo de ~25 %: si pasa, la regla de
    /// «ventilador parado» lo devuelve a la BIOS a los 6 s y avisa.
    /// </summary>
    public const float MinDuty = 20f;

    /// <summary>
    /// Puntos de diferencia entre lo pedido y lo que lee el chip que se dan por buenos: algunos chips guardan el porcentaje
    /// en pasos y devuelven 29 % al escribir 31 %.
    /// </summary>
    public const float DutyTolerance = 3f;

    /// <summary>El chip ya está en el porcentaje pedido (con <see cref="DutyTolerance"/>). Sin lectura, no.</summary>
    public static bool Reached(float? duty, float target) => duty is { } d && MathF.Abs(d - target) <= DutyTolerance;
    public const float MaxDuty = 100f;

    /// <summary>Un canal que gira por encima de esto es una bomba de refrigeración líquida, no un ventilador.</summary>
    public const float PumpRpm = 2500f;

    /// <summary>Duración de la prueba «Identificar» al 100 %.</summary>
    public const int IdentifySeconds = 10;

    /// <summary>Tiempo a 0 RPM en manual antes de devolver el canal a la BIOS.</summary>
    public const int StallSeconds = 6;

    /// <summary>Tiempo sin temperatura de CPU antes de devolverlo todo a la BIOS.</summary>
    public const int SensorLossSeconds = 10;

    /// <summary>Temperaturas que ponen al 100 % los canales en manual (y a las que se vuelve a la normalidad).</summary>
    public const float CpuHotOn = 90f, CpuHotOff = 80f;
    public const float GpuHotOn = 85f, GpuHotOff = 75f;

    public static float ClampDuty(float duty) =>
        float.IsNaN(duty) ? MinDuty : Math.Clamp(MathF.Round(duty, MidpointRounding.AwayFromZero), MinDuty, MaxDuty);
}

/// <summary>Estado de un canal para la interfaz.</summary>
/// <param name="ControlId">Id del sensor de control (el canal).</param>
/// <param name="FanId">Id del sensor de RPM emparejado, si lo hay (para el nombre que eligió el usuario).</param>
/// <param name="Name">Nombre del hardware: «Fan #6».</param>
/// <param name="Duty">Porcentaje actual leído del chip.</param>
/// <param name="LockReason">Si no es null, el canal está bloqueado (bomba) y no se puede controlar.</param>
/// <param name="IdentifySecondsLeft">Segundos que quedan de la prueba «Identificar», o null.</param>
/// <param name="Warning">Último aviso de seguridad del canal (por ejemplo, se paró y volvió a la BIOS).</param>
public sealed record FanChannelInfo(
    string ControlId,
    string? FanId,
    string Name,
    FanMode Mode,
    float ManualDuty,
    float? Duty,
    float? Rpm,
    string? LockReason = null,
    int? IdentifySecondsLeft = null,
    string? Warning = null,
    float? Target = null,
    bool IsGpu = false,
    bool EverSpun = false,
    string? GroupLeader = null,
    string? ChipId = null,
    string? CurveId = null);

/// <param name="Available">Si hay chip de ventiladores controlable.</param>
/// <param name="ThermalOverride">Temperatura alta: los canales controlados están al 100 %.</param>
/// <param name="SensorsLost">Sin lectura de temperatura de CPU: todo ha vuelto a la BIOS.</param>
/// <param name="ActiveCurveId">Curva del modo general, o null si es BIOS.</param>
/// <param name="Curves">Todas las curvas: las de serie y las del usuario.</param>
public sealed record FanStatus(
    bool Available,
    string? Note,
    bool ThermalOverride,
    bool SensorsLost,
    FanChannelInfo[] Channels,
    string? ActiveCurveId = null,
    FanCurveDef[]? Curves = null,
    float? CpuTemperature = null,
    float? GpuTemperature = null)
{
    public static FanStatus Unavailable(string note) => new(false, note, false, false, []);
}

public sealed record FanSetRequest(string ControlId, FanMode Mode, float? Duty = null, string? CurveId = null);

public sealed record FanIdentifyRequest(string ControlId);

/// <summary>«No es una bomba»: desbloquea un canal marcado como bomba por error.</summary>
public sealed record FanUnlockPumpRequest(string ControlId);

/// <summary>Modo general: la curva que siguen los ventiladores en Auto, o null para BIOS.</summary>
public sealed record FanActiveCurveRequest(string? CurveId);

/// <summary>Crea o cambia una curva del usuario (si <see cref="FanCurveDef.Id"/> está vacío, se crea).</summary>
public sealed record FanCurveSaveRequest(FanCurveDef Curve);

public sealed record FanCurveDeleteRequest(string Id);

/// <summary>Une <paramref name="MemberId"/> al grupo de <paramref name="LeaderId"/>, o lo separa si es null.</summary>
public sealed record FanJoinRequest(string MemberId, string? LeaderId);

/// <summary>Temperatura a la que reacciona una curva.</summary>
public enum FanTempSource
{
    /// <summary>Según el ventilador: los de la gráfica, la GPU; los demás, la más alta entre CPU y GPU.</summary>
    Auto,
    /// <summary>La más alta entre CPU y GPU.</summary>
    Max,
    Cpu,
    Gpu,
    /// <summary>El disco más caliente.</summary>
    Disk,
    /// <summary>Un sensor de temperatura concreto (<see cref="FanCurveDef.SensorId"/>): el agua de la líquida, una sonda de la placa…</summary>
    Sensor,
}

/// <summary>Cuánto tiene que durar el calor antes de acelerar.</summary>
public enum FanRiseDelay
{
    None,
    /// <summary>3 segundos.</summary>
    Short,
    /// <summary>10 segundos.</summary>
    Long,
}

/// <summary>A qué ritmo se frena un ventilador al bajar la temperatura.</summary>
public enum FanFallSpeed
{
    Normal,
    Fast,
    Slow,
}

/// <summary>Una curva de la biblioteca. Las de serie (<see cref="BuiltIn"/>) no se pueden cambiar ni borrar.</summary>
/// <param name="Rise">Espera antes de subir, para que un pico corto no acelere los ventiladores.</param>
/// <param name="Fall">Ritmo de bajada.</param>
/// <param name="Margin">Grados que tiene que bajar la temperatura antes de frenar.</param>
/// <param name="SensorId">Sensor que sigue con <see cref="FanTempSource.Sensor"/>.</param>
/// <param name="MixIds">Mezcla: toma la velocidad más alta de estas curvas (sus puntos no se usan).</param>
public sealed record FanCurveDef(string Id, string Name, FanTempSource Source, FanCurvePoint[] Points, bool BuiltIn = false,
    FanRiseDelay Rise = FanRiseDelay.None, FanFallSpeed Fall = FanFallSpeed.Normal, float Margin = 0,
    string? SensorId = null, string[]? MixIds = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsMix => MixIds is { Length: > 0 };
}

/// <summary>Un punto de una curva: a <see cref="Temp"/> °C, <see cref="Duty"/> %.</summary>
public sealed record FanCurvePoint(float Temp, float Duty);

/// <summary>Configuración guardada de un canal.</summary>
public sealed record FanChannelConfig(FanMode Mode, float ManualDuty, string? CurveId = null);

/// <summary>
/// Datos de ventiladores del servicio, en %ProgramData%\Aethervents\fans.json: bombas reconocidas,
/// modo general y configuración de cada canal. Se restauran al arrancar el servicio.
/// </summary>
public sealed class FanServiceData
{
    public const int MaxUserCurves = 20;

    public List<string> PumpControlIds { get; set; } = [];

    /// <summary>Canales que el usuario confirmó que no son bomba («No es una bomba»).</summary>
    public List<string> NotPumpControlIds { get; set; } = [];

    /// <summary>Curva del modo general, o null si es BIOS (valor inicial: no se toca nada).</summary>
    public string? ActiveCurveId { get; set; }

    /// <summary>Curvas creadas por el usuario.</summary>
    public List<FanCurveDef> Curves { get; set; } = [];

    /// <summary>Id del canal → su configuración. Los que no aparecen están en Auto.</summary>
    public Dictionary<string, FanChannelConfig> Channels { get; set; } = [];

    /// <summary>Canal unido → canal que manda en su grupo.</summary>
    public Dictionary<string, string> Groups { get; set; } = [];

    // ---- Formato anterior (solo se leen para migrar) ----
    public FanPreset Preset { get; set; } = FanPreset.Bios;
    public FanCurvePoint[]? BoardCurve { get; set; }
    public FanCurvePoint[]? GpuCurve { get; set; }

    public void Normalize()
    {
        PumpControlIds = (PumpControlIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        NotPumpControlIds = (NotPumpControlIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();

        // Curvas del usuario: válidas, con nombre, sin ids repetidos ni de las de serie.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        Curves = (Curves ?? [])
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Id) && !FanCurves.IsBuiltIn(c.Id) && ids.Add(c.Id))
            .Select(c => (Curve: c, Points: FanCurves.Validate(c.Points, out _)))
            .Where(x => x.Points is not null)
            .Select(x => FanCurves.Clean(x.Curve with { Points = x.Points! }))
            .Take(MaxUserCurves)
            .ToList();
        // Una mezcla a la que le faltan curvas se queda como curva normal, con sus propios puntos.
        var all = FanCurves.BuiltIns.Concat(Curves).ToArray();
        Curves = Curves.Select(c => c.IsMix && FanCurves.MixError(c, all) is not null ? c with { MixIds = null } : c).ToList();

        // Migración del formato anterior (modos fijos y «Personalizado» con dos curvas).
        if (ActiveCurveId is null && Preset != FanPreset.Bios)
        {
            if (Preset == FanPreset.Custom)
            {
                var custom = new FanCurveDef("custom-board", "Personalizada", FanTempSource.Auto,
                    FanCurves.Validate(BoardCurve, out _) ?? FanCurves.DefaultCustom());
                if (Curves.All(c => c.Id != custom.Id) && Curves.Count < MaxUserCurves)
                    Curves.Add(custom);
                ActiveCurveId = custom.Id;
            }
            else
            {
                ActiveCurveId = FanCurves.BuiltInId(Preset);
            }
        }
        Preset = FanPreset.Bios;
        BoardCurve = GpuCurve = null;

        if (ActiveCurveId is not null && FindCurve(ActiveCurveId) is null)
            ActiveCurveId = null;

        Channels = (Channels ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Key) && c.Value is not null && Enum.IsDefined(c.Value.Mode))
            .ToDictionary(c => c.Key, c => Clean(c.Value));

        // Grupos de un solo nivel: nadie se une a sí mismo ni a un canal que ya está unido a otro.
        var groups = (Groups ?? []).Where(g => !string.IsNullOrWhiteSpace(g.Key) && !string.IsNullOrWhiteSpace(g.Value)
                                               && g.Key != g.Value).ToDictionary(g => g.Key, g => g.Value);
        Groups = groups.Where(g => !groups.ContainsKey(g.Value)).ToDictionary(g => g.Key, g => g.Value);
    }

    /// <summary>Busca una curva por id entre las de serie y las del usuario.</summary>
    public FanCurveDef? FindCurve(string? id) =>
        id is null ? null : FanCurves.BuiltInCurve(id) ?? Curves.FirstOrDefault(c => c.Id == id);

    /// <summary>Un canal que sigue una curva que ya no existe pasa a seguir el modo general.</summary>
    private FanChannelConfig Clean(FanChannelConfig config)
    {
        config = config with { ManualDuty = FanLimits.ClampDuty(config.ManualDuty) };
        if (config.Mode == FanMode.Curve && FindCurve(config.CurveId) is null)
            return config with { Mode = FanMode.Auto, CurveId = null };
        return config.Mode == FanMode.Curve ? config : config with { CurveId = null };
    }
}
