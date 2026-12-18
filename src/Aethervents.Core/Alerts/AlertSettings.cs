using System.Globalization;

namespace Aethervents.Core.Alerts;

/// <summary>
/// Cuándo avisar. Los valores por defecto son los de siempre (90 °C, 85 °C, 500 RPM). Valen para las notificaciones
/// de Windows y para la línea «Todo en orden» del Inicio. Las protecciones de los ventiladores no dependen de esto.
/// </summary>
public sealed class AlertSettings
{
    public const float MinCpuHot = 60, MaxCpuHot = 105;
    public const float MinGpuHot = 60, MaxGpuHot = 100;
    public const float MinPumpLowRpm = 200, MaxPumpLowRpm = 2000;

    public float CpuHot { get; set; } = AlertEngine.CpuHot;
    public float GpuHot { get; set; } = AlertEngine.GpuHot;
    public float PumpLowRpm { get; set; } = AlertEngine.PumpLowRpm;
    public bool FanStopped { get; set; } = true;
    public bool ServiceDown { get; set; } = true;

    public void Normalize()
    {
        CpuHot = Clamp(CpuHot, AlertEngine.CpuHot, MinCpuHot, MaxCpuHot);
        GpuHot = Clamp(GpuHot, AlertEngine.GpuHot, MinGpuHot, MaxGpuHot);
        PumpLowRpm = Clamp(PumpLowRpm, AlertEngine.PumpLowRpm, MinPumpLowRpm, MaxPumpLowRpm);
    }

    private static float Clamp(float value, float fallback, float min, float max) =>
        float.IsFinite(value) ? Math.Clamp(MathF.Round(value), min, max) : fallback;
}

/// <summary>Un aviso que salió, para la lista «Últimos avisos».</summary>
public sealed record AlertLogEntry(DateTimeOffset At, string Title, string Message);

/// <summary>Los últimos avisos, del más nuevo al más viejo. Se guarda en el perfil del usuario.</summary>
public sealed class AlertLog
{
    public const int Max = 30;

    public List<AlertLogEntry> Entries { get; set; } = [];

    public void Add(Alert alert, DateTimeOffset at)
    {
        Entries.Insert(0, new AlertLogEntry(at, alert.Title, alert.Message));
        Normalize();
    }

    public void Normalize()
    {
        Entries = (Entries ?? []).Where(e => e is not null).OrderByDescending(e => e.At).Take(Max).ToList();
    }

    /// <summary>«Ahora», «Hace 5 min», «Hoy, 13:00», «Ayer, 18:30» o «13/12, 14:30», en la hora local dada.</summary>
    public static string When(DateTimeOffset at, DateTimeOffset now, TimeSpan localOffset)
    {
        var ago = now - at;
        if (ago < TimeSpan.FromMinutes(1))
            return "Ahora";
        if (ago < TimeSpan.FromHours(1))
            return $"Hace {(int)ago.TotalMinutes} min";
        var local = at.ToOffset(localOffset);
        var today = now.ToOffset(localOffset).Date;
        string time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == today)
            return "Hoy, " + time;
        if (local.Date == today.AddDays(-1))
            return "Ayer, " + time;
        return local.ToString("dd/MM", CultureInfo.InvariantCulture) + ", " + time;
    }
}
