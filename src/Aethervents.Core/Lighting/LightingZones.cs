namespace Aethervents.Core.Lighting;

/// <summary>Una zona de un dispositivo tal como la ve la interfaz (I5).</summary>
/// <param name="Leds">LED de la zona. Las tiras ARGB sin configurar en OpenRGB salen con 0.</param>
/// <param name="CurrentColor">Color que lleva ahora (vista previa).</param>
/// <param name="Own">Tiene su propio modo; si no, sigue al dispositivo.</param>
public sealed record LightingZoneInfo(string Name, int Leds, string? CurrentColor = null, bool Own = false);

/// <summary>
/// I5: luces por zona. Un dispositivo puede dar a cada zona su propio modo (Apagada, Estático, Respiración
/// o Temperatura). Arcoíris y los efectos del propio dispositivo van siempre por todo el dispositivo.
/// Lógica pura, sin OpenRGB.
/// </summary>
public static class LightingZones
{
    /// <summary>Modos que puede tener una zona.</summary>
    public static bool IsZoneMode(LightingMode mode) =>
        mode is LightingMode.Off or LightingMode.Static or LightingMode.Breathing or LightingMode.Temperature;

    /// <summary>Con Arcoíris o un efecto del dispositivo, las zonas no se usan.</summary>
    public static bool DeviceAllowsZones(LightingMode deviceMode) =>
        deviceMode is not (LightingMode.Rainbow or LightingMode.Hardware);

    public static bool HasZones(LightingEffect effect) => effect.Zones is { Count: > 0 };

    /// <summary>El dispositivo manda un color distinto por zona.</summary>
    public static bool Applies(LightingEffect effect) => HasZones(effect) && DeviceAllowsZones(effect.Mode);

    /// <summary>Efecto inicial de una zona que pasa a tener el suyo: una copia del dispositivo con un modo de zona.</summary>
    public static LightingEffect StartFrom(LightingEffect device)
    {
        var zone = device.Clone();
        zone.Zones = null;
        zone.HardwareMode = null;
        if (!IsZoneMode(zone.Mode))
            zone.Mode = LightingMode.Static;
        return zone;
    }

    /// <summary>
    /// Color de cada LED del dispositivo: los LED van en el orden de sus zonas. Las zonas sin color propio llevan el del
    /// dispositivo; si las zonas no cubren todos los LED, el resto también. Nunca más LED de los que tiene.
    /// </summary>
    public static RgbColor[] Compose(IReadOnlyList<OpenRgbZone> zones, int ledCount, RgbColor deviceColor,
        IReadOnlyDictionary<string, RgbColor> zoneColors)
    {
        var colors = new RgbColor[Math.Max(0, ledCount)];
        Array.Fill(colors, deviceColor);
        int at = 0;
        foreach (var zone in zones)
        {
            int count = (int)Math.Min(zone.LedCount, (uint)Math.Max(0, colors.Length - at));
            if (count > 0 && zoneColors.TryGetValue(zone.Name, out var color))
                Array.Fill(colors, color, at, count);
            at += count;
            if (at >= colors.Length)
                break;
        }
        return colors;
    }
}
