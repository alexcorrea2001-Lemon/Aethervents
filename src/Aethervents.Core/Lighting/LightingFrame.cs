namespace Aethervents.Core.Lighting;

/// <summary>Cálculo de cada vuelta del bucle de luces, por dispositivo. Lógica pura.</summary>
public static class LightingFrame
{
    /// <summary>Respiración y Arcoíris: unas 25 veces por segundo.</summary>
    public static readonly TimeSpan AnimatedDelay = TimeSpan.FromMilliseconds(40);

    /// <summary>Temperatura: el color se acerca poco a poco al de la lectura.</summary>
    public static readonly TimeSpan TemperatureDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>Estático y Apagada: basta con comprobar una vez por segundo.</summary>
    public static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);

    /// <summary>Espera hasta la siguiente vuelta: la del efecto más exigente entre los activos.</summary>
    public static TimeSpan NextDelay(IEnumerable<LightingEffect> active)
    {
        var delay = IdleDelay;
        foreach (var effect in active)
        {
            if (LightingEffects.IsAnimated(effect.Mode))
                return AnimatedDelay;
            if (effect.Mode == LightingMode.Temperature)
                delay = TemperatureDelay;
        }
        return delay;
    }

    /// <summary>Color al que debe ir el dispositivo, con la temperatura de la fuente de su efecto.</summary>
    public static RgbColor Target(LightingEffect effect, double seconds, float? cpu, float? gpu) =>
        LightingEffects.ColorAt(effect, seconds, LightingEffects.Temperature(effect.Source, cpu, gpu));

    /// <summary>En Temperatura se acerca un 20 % al objetivo en cada vuelta; el resto va directo.</summary>
    public static RgbColor Smooth(LightingMode mode, RgbColor? previous, RgbColor target) =>
        mode == LightingMode.Temperature && previous is { } prev ? prev.Lerp(target, 0.2) : target;
}
