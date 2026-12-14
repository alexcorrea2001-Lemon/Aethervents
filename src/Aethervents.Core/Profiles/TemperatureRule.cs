using Aethervents.Core.Lighting;

namespace Aethervents.Core.Profiles;

/// <summary>Límites de las reglas por temperatura.</summary>
public static class TemperatureRuleLimits
{
    public const int MaxRules = 10;
    public const float MinLimit = 40;
    public const float MaxLimit = 100;

    /// <summary>Una regla activa solo se quita cuando la temperatura baja estos grados por debajo del límite.</summary>
    public const float Hysteresis = 5;

    /// <summary>La temperatura tiene que estar por encima del límite estos segundos seguidos para activar la regla.</summary>
    public const int HoldSeconds = 10;
}

/// <summary>«Si <see cref="Source"/> pasa de <see cref="LimitC"/> °C, usar el perfil <see cref="ProfileId"/>».</summary>
public sealed class TemperatureRule
{
    public string Id { get; set; } = "";
    public LightingSource Source { get; set; } = LightingSource.Max;
    public float LimitC { get; set; } = 80;
    public string ProfileId { get; set; } = "";
    public bool Enabled { get; set; } = true;

    public TemperatureRule Clone() => new() { Id = Id, Source = Source, LimitC = LimitC, ProfileId = ProfileId, Enabled = Enabled };

    /// <summary>«temperatura de la gráfica (75 °C)»: sale en «Lo puso la regla de …».</summary>
    public string Describe() => Source switch
    {
        LightingSource.Cpu => $"temperatura del procesador ({LimitC:0} °C)",
        LightingSource.Gpu => $"temperatura de la gráfica ({LimitC:0} °C)",
        _ => $"temperatura más alta ({LimitC:0} °C)",
    };

    /// <summary>
    /// La regla como una regla de juego sin ejecutable: así el cambio de perfil, la foto de antes y la vuelta
    /// (<see cref="GameRuleEngine.Plan"/>) sirven igual para las dos clases de reglas.
    /// </summary>
    public GameRule ToActiveRule() => new() { Id = "temp:" + Id, Exe = "", Name = Describe(), ProfileId = ProfileId, Enabled = true };
}
