using Aethervents.Core.Lighting;

namespace Aethervents.Core.Profiles;

/// <summary>
/// Decide qué regla por temperatura está activa. Una regla salta cuando la temperatura se mantiene por encima de su límite
/// <see cref="TemperatureRuleLimits.HoldSeconds"/> segundos seguidos, y se quita cuando baja
/// <see cref="TemperatureRuleLimits.Hysteresis"/> grados por debajo: así no parpadea alrededor del límite.
/// No toca el hardware; el servicio le pasa las temperaturas y la hora cada vuelta.
/// </summary>
public sealed class TemperatureRuleEngine
{
    private sealed class State
    {
        public bool Active;
        public TimeSpan? Since;
    }

    private readonly Dictionary<string, State> _states = new(StringComparer.Ordinal);

    /// <returns>La regla activa de límite más alto (a igualdad, la primera de la lista), o null.</returns>
    public TemperatureRule? Step(float? cpu, float? gpu, IReadOnlyList<TemperatureRule> rules, TimeSpan now)
    {
        var enabled = rules.Where(r => r.Enabled).ToArray();
        foreach (var gone in _states.Keys.Where(id => enabled.All(r => r.Id != id)).ToArray())
            _states.Remove(gone);

        TemperatureRule? winner = null;
        foreach (var rule in enabled)
        {
            if (!_states.TryGetValue(rule.Id, out var state))
                _states[rule.Id] = state = new State();

            if (LightingEffects.Temperature(rule.Source, cpu, gpu) is { } temperature)
            {
                if (temperature > rule.LimitC)
                {
                    if (!state.Active)
                    {
                        state.Since ??= now;
                        if ((now - state.Since.Value).TotalSeconds >= TemperatureRuleLimits.HoldSeconds)
                            state.Active = true;
                    }
                }
                else if (temperature <= rule.LimitC - TemperatureRuleLimits.Hysteresis)
                {
                    state.Active = false;
                    state.Since = null;
                }
                else if (!state.Active)
                {
                    // Entre «límite - margen» y el límite no cuenta como por encima: la espera empieza de nuevo.
                    state.Since = null;
                }
            }

            if (state.Active && (winner is null || rule.LimitC > winner.LimitC))
                winner = rule;
        }
        return winner;
    }
}
