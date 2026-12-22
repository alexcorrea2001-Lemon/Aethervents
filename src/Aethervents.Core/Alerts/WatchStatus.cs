using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Alerts;

/// <summary>Un ventilador, con lo justo para los avisos y el icono de la bandeja.</summary>
public sealed record WatchFan(string ControlId, string? FanId, string Name, float? Rpm, float? Duty, bool EverSpun, bool IsPump);

/// <summary>
/// E2: lo que la app pregunta cada 10 s desde la bandeja. Unos cientos de bytes, en lugar de la lista completa
/// de sensores y el estado de los ventiladores con todas sus curvas.
/// </summary>
public sealed record WatchStatus(float? Cpu, float? Gpu, WatchFan[] Fans)
{
    public static WatchStatus From(SensorSnapshot? snapshot, FanStatus fans)
    {
        var summary = snapshot is null ? null : SensorSummary.From(snapshot);
        return new(summary?.Cpu?.Temperature?.Value, summary?.Gpu?.Temperature?.Value, FansFrom(fans));
    }

    public static WatchFan[] FansFrom(FanStatus? fans) => fans?.Channels
        // Bomba: bloqueada como bomba y con lectura alguna vez (no un conector vacío).
        .Select(c => new WatchFan(c.ControlId, c.FanId, c.Name, c.Rpm, c.Duty, c.EverSpun, IsPump: c.LockReason is not null && !c.IsGpu))
        .ToArray() ?? [];
}

/// <summary>M3: el texto que sale al pasar el ratón por el icono de la bandeja.</summary>
public static class TrayText
{
    /// <summary>Límite de Windows.</summary>
    public const int MaxLength = 127;

    public static string Build(bool serviceUp, WatchStatus? status)
    {
        if (!serviceUp || status is null)
            return "Aethervents\nEl servicio no responde";
        var lines = new List<string> { "Aethervents" };
        string temps = string.Join(" · ", new[]
        {
            status.Cpu is { } cpu ? $"Procesador {cpu:0} °C" : null,
            status.Gpu is { } gpu ? $"Gráfica {gpu:0} °C" : null,
        }.OfType<string>());
        if (temps.Length > 0)
            lines.Add(temps);
        if (status.Fans.FirstOrDefault(f => f is { IsPump: true, EverSpun: true, Rpm: not null }) is { } pump)
            lines.Add($"Bomba {pump.Rpm:0} RPM");
        string text = string.Join('\n', lines);
        return text.Length <= MaxLength ? text : text[..MaxLength];
    }
}
