namespace Aethervents.Core.Fans;

/// <summary>Quién manda en un canal de ventilador.</summary>
public enum FanMode
{
    /// <summary>La BIOS (valor inicial: Aethervents no toca el canal).</summary>
    Bios,
    /// <summary>Porcentaje fijo elegido por el usuario.</summary>
    Manual,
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
        float.IsNaN(duty) ? MinDuty : Math.Clamp(MathF.Round(duty), MinDuty, MaxDuty);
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
    string? Warning = null);

/// <param name="Available">Si hay chip de ventiladores controlable.</param>
/// <param name="ThermalOverride">Temperatura alta: los canales en manual están al 100 %.</param>
/// <param name="SensorsLost">Sin lectura de temperatura de CPU: todo ha vuelto a la BIOS.</param>
public sealed record FanStatus(
    bool Available,
    string? Note,
    bool ThermalOverride,
    bool SensorsLost,
    FanChannelInfo[] Channels)
{
    public static FanStatus Unavailable(string note) => new(false, note, false, false, []);
}

public sealed record FanSetRequest(string ControlId, FanMode Mode, float? Duty = null);

public sealed record FanIdentifyRequest(string ControlId);

/// <summary>Canales que el servicio ha reconocido como bombas. Se guarda en %ProgramData%\Aethervents\fans.json.</summary>
public sealed class FanServiceData
{
    public List<string> PumpControlIds { get; set; } = [];

    public void Normalize() =>
        PumpControlIds = (PumpControlIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
}
