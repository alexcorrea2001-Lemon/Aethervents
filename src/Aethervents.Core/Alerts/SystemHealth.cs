namespace Aethervents.Core.Alerts;

public enum HealthLevel { Warning, Critical }

/// <summary>Un problema de ahora mismo, con su gravedad y una frase corta para el Inicio.</summary>
public sealed record HealthIssue(HealthLevel Level, string Text);

/// <summary>
/// Lo que falla ahora mismo, con las mismas reglas que las notificaciones (<see cref="AlertEngine"/>), pero sin
/// esperar ni repetir: sirve para la línea «Todo en orden» del Inicio. Lo grave va primero.
/// </summary>
public static class SystemHealth
{
    public static IReadOnlyList<HealthIssue> Check(AlertInput input, bool thermalOverride, bool sensorsLost, AlertSettings? settings = null)
    {
        var s = settings ?? new AlertSettings();
        var issues = new List<HealthIssue>();
        if (!input.ServiceUp)
        {
            issues.Add(new(HealthLevel.Critical, "El servicio no responde: los ventiladores están en manos de la BIOS"));
            return issues;
        }

        if (sensorsLost)
            issues.Add(new(HealthLevel.Critical, "Sin temperatura del procesador: los ventiladores han vuelto a la BIOS"));
        if (input.CpuTemp is { } cpu && cpu >= s.CpuHot)
            issues.Add(new(HealthLevel.Critical, $"Procesador muy caliente: {cpu:0} °C"));
        if (input.GpuTemp is { } gpu && gpu >= s.GpuHot)
            issues.Add(new(HealthLevel.Critical, $"Tarjeta gráfica muy caliente: {gpu:0} °C"));

        foreach (var fan in input.Fans)
        {
            if (fan.Rpm is not { } rpm || !fan.EverSpun)
                continue;
            if (fan.IsPump && rpm < s.PumpLowRpm)
                issues.Add(new(HealthLevel.Critical, $"La bomba «{fan.Name}» va lenta: {rpm:0} RPM"));
            else if (!fan.IsPump && s.FanStopped && rpm < 1f && fan.Duty >= AlertEngine.FanStopDuty)
                issues.Add(new(HealthLevel.Warning, $"«{fan.Name}» no gira aunque recibe el {fan.Duty:0} %"));
        }

        if (thermalOverride)
            issues.Add(new(HealthLevel.Warning, "Temperatura alta: los ventiladores en manual van al 100 %"));

        return issues.OrderByDescending(i => i.Level).ToList();
    }

    /// <summary>La línea del Inicio: «Todo en orden · N activos», o el primer problema y cuántos más hay.</summary>
    public static string Summary(IReadOnlyList<HealthIssue> issues, int spinning)
    {
        if (issues.Count == 0)
            return spinning == 1 ? "Todo en orden · 1 activo" : $"Todo en orden · {spinning} activos";
        int more = issues.Count - 1;
        return more switch
        {
            0 => issues[0].Text,
            1 => issues[0].Text + " · y 1 aviso más",
            _ => $"{issues[0].Text} · y {more} avisos más",
        };
    }
}
