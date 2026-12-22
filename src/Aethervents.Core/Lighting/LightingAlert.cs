using Aethervents.Core.Alerts;
using Aethervents.Core.Fans;

namespace Aethervents.Core.Lighting;

/// <summary>
/// H2: decide si las luces tienen que avisar en rojo: mucho calor (la misma regla que pone los ventiladores al 100 %)
/// o una bomba parada o muy lenta durante unos segundos.
/// </summary>
public sealed class LightingAlert
{
    private static readonly TimeSpan PumpTime = TimeSpan.FromSeconds(6);
    private DateTimeOffset? _pumpSlowSince;

    public bool Update(DateTimeOffset now, FanStatus fans)
    {
        bool slow = fans.Channels.Any(c => c.LockReason is not null && !c.IsGpu && c.EverSpun && c.Rpm < AlertEngine.PumpLowRpm);
        _pumpSlowSince = slow ? _pumpSlowSince ?? now : null;
        return fans.ThermalOverride || (_pumpSlowSince is { } since && now - since >= PumpTime);
    }

    /// <summary>Los mismos ajustes con todos los dispositivos controlados parpadeando en rojo. No cambia los originales.</summary>
    public static LightingSettings Override(LightingSettings settings)
    {
        var red = settings.Clone();
        red.Custom.Clear();
        red.SetGeneral(new LightingEffect { Mode = LightingMode.Breathing, Color = "#FF0000", Brightness = 100, Speed = 10 });
        return red;
    }
}
