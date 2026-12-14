namespace Aethervents.Core.Profiles;

/// <summary>Qué hacer tras una vuelta del motor: tomar la foto de antes de jugar, aplicar un perfil o volver a la foto.</summary>
public readonly record struct RuleTransition(bool TakeSnapshot, string? ApplyProfileId, bool Restore);

/// <summary>
/// Decide qué regla por juego manda según los programas abiertos: la del último juego que se abrió y sigue abierto.
/// No toca el hardware; el servicio le pasa los nombres de proceso cada pocos segundos.
/// </summary>
public sealed class GameRuleEngine
{
    // Ejecutables con regla activa, en el orden en que se abrieron.
    private readonly List<string> _order = [];

    /// <param name="processNames">Nombres de proceso como los da Windows (sin «.exe»).</param>
    /// <returns>La regla que manda, o null si no hay ningún juego con regla abierto.</returns>
    public GameRule? Step(IEnumerable<string> processNames, IReadOnlyList<GameRule> rules)
    {
        var active = new Dictionary<string, GameRule>(StringComparer.Ordinal);
        foreach (var rule in rules)
            if (rule.Enabled && GameRule.NormalizeExe(rule.Exe) is { Length: > 0 } exe)
                active.TryAdd(exe, rule);

        var running = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in processNames)
            if (GameRule.NormalizeExe(name) is { Length: > 0 } exe && seen.Add(exe))
                running.Add(exe);

        _order.RemoveAll(exe => !seen.Contains(exe) || !active.ContainsKey(exe));
        foreach (var exe in running)
            if (active.ContainsKey(exe) && !_order.Contains(exe))
                _order.Add(exe);

        return _order.Count == 0 ? null : active[_order[^1]];
    }

    /// <summary>Qué hacer al pasar de la regla <paramref name="before"/> a <paramref name="after"/>.</summary>
    /// <param name="hasSnapshot">Ya hay una foto de antes de jugar (por ejemplo, tras reiniciar el servicio).</param>
    public static RuleTransition Plan(GameRule? before, GameRule? after, bool hasSnapshot)
    {
        if (after is not null)
        {
            if (before is null)
                return new RuleTransition(!hasSnapshot, after.ProfileId, false);
            return before.Id == after.Id && before.ProfileId == after.ProfileId
                ? default
                : new RuleTransition(false, after.ProfileId, false);
        }
        return hasSnapshot ? new RuleTransition(false, null, true) : default;
    }
}
