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
}

/// <summary>Límites de seguridad del control de ventiladores.</summary>
public static class FanLimits
{
    /// <summary>Por debajo de este porcentaje muchos ventiladores se paran.</summary>
    public const float MinDuty = 30f;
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
    string? ChipId = null);

/// <param name="Available">Si hay chip de ventiladores controlable.</param>
/// <param name="ThermalOverride">Temperatura alta: los canales en manual están al 100 %.</param>
/// <param name="SensorsLost">Sin lectura de temperatura de CPU: todo ha vuelto a la BIOS.</param>
/// <param name="SourceTemperature">Temperatura que siguen los ventiladores de la placa en Auto.</param>
/// <param name="GpuTemperature">Temperatura que siguen los de la gráfica en Auto.</param>
public sealed record FanStatus(
    bool Available,
    string? Note,
    bool ThermalOverride,
    bool SensorsLost,
    FanChannelInfo[] Channels,
    FanPreset Preset = FanPreset.Bios,
    float? SourceTemperature = null,
    float? GpuTemperature = null,
    FanCurvePoint[]? BoardCurve = null,
    FanCurvePoint[]? GpuCurve = null,
    FanTempSource BoardSource = FanTempSource.Max)
{
    public static FanStatus Unavailable(string note) => new(false, note, false, false, []);
}

public sealed record FanSetRequest(string ControlId, FanMode Mode, float? Duty = null);

public sealed record FanIdentifyRequest(string ControlId);

public sealed record FanPresetRequest(FanPreset Preset);

/// <summary>Une <paramref name="MemberId"/> al grupo de <paramref name="LeaderId"/>, o lo separa si es null.</summary>
public sealed record FanJoinRequest(string MemberId, string? LeaderId);

/// <summary>Curva del modo Personalizado: la de la placa (con su temperatura de referencia) o la de la gráfica.</summary>
public sealed record FanCurveRequest(FanCurveTarget Target, FanCurvePoint[] Points, FanTempSource Source = FanTempSource.Max);

public enum FanCurveTarget
{
    Board,
    Gpu,
}

/// <summary>Temperatura que sigue la curva de la placa.</summary>
public enum FanTempSource
{
    /// <summary>La más alta entre CPU y GPU.</summary>
    Max,
    Cpu,
    Gpu,
}

/// <summary>Un punto de una curva: a <see cref="Temp"/> °C, <see cref="Duty"/> %.</summary>
public sealed record FanCurvePoint(float Temp, float Duty);

/// <summary>Configuración guardada de un canal.</summary>
public sealed record FanChannelConfig(FanMode Mode, float ManualDuty);

/// <summary>
/// Datos de ventiladores del servicio, en %ProgramData%\Aethervents\fans.json: bombas reconocidas,
/// modo general y configuración de cada canal. Se restauran al arrancar el servicio.
/// </summary>
public sealed class FanServiceData
{
    public List<string> PumpControlIds { get; set; } = [];

    public FanPreset Preset { get; set; } = FanPreset.Bios;

    /// <summary>Id del canal → su configuración. Los que no aparecen están en Auto.</summary>
    public Dictionary<string, FanChannelConfig> Channels { get; set; } = [];

    /// <summary>Canal unido → canal que manda en su grupo.</summary>
    public Dictionary<string, string> Groups { get; set; } = [];

    /// <summary>Curvas del modo Personalizado. Empiezan como la de Equilibrado.</summary>
    public FanCurvePoint[] BoardCurve { get; set; } = FanCurves.DefaultCustom();
    public FanCurvePoint[] GpuCurve { get; set; } = FanCurves.DefaultCustom();
    public FanTempSource BoardSource { get; set; } = FanTempSource.Max;

    public void Normalize()
    {
        PumpControlIds = (PumpControlIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (!Enum.IsDefined(Preset))
            Preset = FanPreset.Bios;
        Channels = (Channels ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Key) && c.Value is not null && Enum.IsDefined(c.Value.Mode))
            .ToDictionary(c => c.Key, c => c.Value with { ManualDuty = FanLimits.ClampDuty(c.Value.ManualDuty) });

        // Grupos de un solo nivel: nadie se une a sí mismo ni a un canal que ya está unido a otro.
        var groups = (Groups ?? []).Where(g => !string.IsNullOrWhiteSpace(g.Key) && !string.IsNullOrWhiteSpace(g.Value)
                                               && g.Key != g.Value).ToDictionary(g => g.Key, g => g.Value);
        Groups = groups.Where(g => !groups.ContainsKey(g.Value)).ToDictionary(g => g.Key, g => g.Value);

        BoardCurve = FanCurves.Validate(BoardCurve, out _) ?? FanCurves.DefaultCustom();
        GpuCurve = FanCurves.Validate(GpuCurve, out _) ?? FanCurves.DefaultCustom();
        if (!Enum.IsDefined(BoardSource))
            BoardSource = FanTempSource.Max;
    }
}
