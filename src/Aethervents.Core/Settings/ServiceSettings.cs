namespace Aethervents.Core.Settings;

/// <summary>
/// Ajustes del servicio. Son del equipo y se guardan en %ProgramData%\Aethervents\service.json.
/// Solo el servicio los escribe; la interfaz los pide y los cambia a través del canal IPC.
/// </summary>
public sealed class ServiceSettings
{
    public const int MinSensorIntervalMs = 1000;
    public const int MaxSensorIntervalMs = 10000;
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 365;

    /// <summary>
    /// Intervalo de lectura de sensores. 2 s por defecto: en la Fase 0 cada lectura tardó unos 245 ms.
    /// </summary>
    public int SensorIntervalMs { get; set; } = 2000;

    public int HistoryRetentionDays { get; set; } = 7;

    /// <summary>H2: las luces parpadean en rojo con mucho calor o si la bomba se para. Apagado de serie.</summary>
    public bool LightsAlert { get; set; }

    public void Normalize()
    {
        SensorIntervalMs = Math.Clamp(SensorIntervalMs, MinSensorIntervalMs, MaxSensorIntervalMs);
        HistoryRetentionDays = Math.Clamp(HistoryRetentionDays, MinRetentionDays, MaxRetentionDays);
    }
}
