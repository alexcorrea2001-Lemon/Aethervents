using System.Globalization;
using System.Text;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Diagnostics;

/// <summary>Lo que entra en el diagnóstico. Cualquier parte puede faltar (servicio parado, sin OpenRGB…).</summary>
public sealed record DiagnosticInput(
    string AppVersion,
    string Os,
    ServiceStatus? Service,
    SensorSnapshot? Sensors,
    FanStatus? Fans,
    LightingStatus? Lighting,
    double? AppMemoryMb,
    double? AppCpuPercent,
    ActivityLog? Activity = null);

/// <summary>
/// Texto plano para pegar en el chat cuando algo falla: versión, equipo, ventiladores, luces y consumo.
/// Sin datos personales (ni usuario ni rutas). Cifras sin separador de miles.
/// </summary>
public static class DiagnosticReport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Build(DiagnosticInput input)
    {
        var sb = new StringBuilder();
        sb.Append("Aethervents ").Append(input.AppVersion).Append('\n');
        sb.Append("Sistema: ").Append(input.Os).Append('\n');

        // Servicio y consumo
        if (input.Service is { } service)
        {
            sb.Append("Servicio: ").Append(service.Version)
              .Append(service.HardwareReady ? ", hardware listo" : ", hardware no listo");
            if (!string.IsNullOrEmpty(service.HardwareNote))
                sb.Append(" (").Append(service.HardwareNote).Append(')');
            sb.Append('\n');
            sb.Append("Consumo del servicio: ").Append(Mb(service.MemoryMb)).Append(", ").Append(Cpu(service.CpuPercent)).Append('\n');
            if (service.CoreHardwareSeconds is { } core)
            {
                sb.Append("Arranque del hardware: procesador y gráfica en ").Append(core.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s");
                if (service.AllHardwareSeconds is { } all)
                    sb.Append(", todo en ").Append(all.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s");
                sb.Append('\n');
            }
        }
        else
        {
            sb.Append("Servicio: no responde\n");
        }
        sb.Append("Consumo de la app: ").Append(Mb(input.AppMemoryMb)).Append(", ").Append(Cpu(input.AppCpuPercent)).Append('\n');

        // Hardware
        if (input.Sensors is { Hardware.Length: > 0 } sensors)
        {
            sb.Append("\nHardware:\n");
            foreach (var hw in sensors.Hardware.Where(h => h.Kind is HardwareKind.Cpu or HardwareKind.Gpu or HardwareKind.Motherboard or HardwareKind.SuperIo))
                sb.Append("- ").Append(hw.Kind).Append(": ").Append(OneLine(hw.Name)).Append('\n');
        }

        // Ventiladores
        sb.Append("\nVentiladores:");
        if (input.Fans is not { } fans)
        {
            sb.Append(" sin datos\n");
        }
        else
        {
            sb.Append(fans.Available ? "" : " no disponibles").Append(fans.Note is { } note ? $" ({OneLine(note)})" : "")
              .Append(" · modo general: ").Append(fans.ActiveCurveId is null ? "BIOS" : CurveName(fans)).Append('\n');
            foreach (var c in fans.Channels)
            {
                sb.Append("- ").Append(OneLine(c.Name)).Append(" [").Append(c.ChipId ?? "?").Append(c.IsGpu ? ", GPU" : "").Append("]: ")
                  .Append(c.Duty is { } d ? $"{d.ToString("0", Inv)} %" : "— %")
                  .Append(c.Target is { } t ? $" (objetivo {t.ToString("0", Inv)} %)" : "")
                  .Append(", ").Append(c.Rpm is { } r ? $"{Math.Round(r).ToString("0", Inv)} RPM" : "sin RPM")
                  .Append(", ").Append(c.Mode);
                if (!c.IsGpu && !c.EverSpun && c.Rpm is null or 0f)
                    sb.Append(", sin ventilador");
                if (c.GroupLeader is not null)
                    sb.Append(", unido a ").Append(c.GroupLeader);
                if (c.LockReason is not null)
                    sb.Append(", bloqueado: ").Append(OneLine(c.LockReason));
                if (c.Warning is not null)
                    sb.Append(", aviso: ").Append(OneLine(c.Warning));
                sb.Append('\n');
            }
        }

        // Luces
        sb.Append("\nIluminación:");
        if (input.Lighting is not { } lighting)
        {
            sb.Append(" sin datos\n");
        }
        else
        {
            sb.Append(lighting.Connected ? " conectada a " + OneLine(lighting.ServerName ?? "OpenRGB") : " sin conectar")
              .Append(lighting.Settings.Enabled ? ", control activado" : ", control desactivado")
              .Append(lighting.Note is { } n ? $" ({OneLine(n)})" : "").Append('\n');
            foreach (var d in lighting.Devices)
            {
                sb.Append("- ").Append(OneLine(d.Name)).Append(" (").Append(OneLine(d.TypeName)).Append("): ")
                  .Append(d.Enabled ? LightingEffects.ModeName(d.Mode) : "sin controlar")
                  .Append(", ").Append(d.Zones).Append(" zonas, ").Append(d.Leds).Append(" LED");
                if (!d.Supported)
                    sb.Append(", no compatible");
                if (d.HardwareModes is { Length: > 0 } modes)
                    sb.Append(", efectos propios: ").Append(string.Join(", ", modes.Select(OneLine)));
                sb.Append('\n');
            }
        }

        // Actividad: los últimos sucesos del servicio, en UTC (sin depender de la zona horaria de quien lo lea).
        if (input.Activity is { Entries.Count: > 0 } activity)
        {
            sb.Append("Actividad reciente:\n");
            foreach (var e in activity.Entries.Take(15))
                sb.Append("- ").Append(e.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm", Inv)).Append(" UTC  ").Append(OneLine(e.Text)).Append('\n');
        }

        return sb.ToString();
    }

    private static string CurveName(FanStatus fans) =>
        fans.Curves?.FirstOrDefault(c => c.Id == fans.ActiveCurveId)?.Name ?? fans.ActiveCurveId ?? "BIOS";

    private static string Mb(double? mb) => mb is { } v ? $"{v.ToString("0.0", Inv)} MB de RAM" : "RAM sin medir";

    private static string Cpu(double? cpu) => cpu is { } v ? $"{v.ToString("0.00", Inv)} % de CPU" : "CPU sin medir";

    // Una línea por elemento aunque el nombre traiga saltos.
    private static string OneLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ');
}
