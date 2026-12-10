namespace Aethervents.Core.Fans;

/// <summary>Lo que hace falta saber de un canal para decidir si se puede unir.</summary>
public sealed record FanGroupCandidate(string Id, string ChipId, bool IsLocked);

/// <summary>
/// Reglas para unir canales. Un grupo tiene un canal que manda (el líder) y uno o varios unidos;
/// las órdenes al líder se copian a los unidos. Solo un nivel: un líder no se une a otro canal y un
/// unido no puede ser líder. Solo canales del mismo chip (placa con placa, gráfica con gráfica) y sin bloquear.
/// </summary>
public static class FanGroupRules
{
    /// <returns>Mensaje de error, o null si la unión es válida.</returns>
    public static string? Validate(string memberId, string leaderId,
        IReadOnlyDictionary<string, string> groups, IReadOnlyDictionary<string, FanGroupCandidate> channels)
    {
        if (memberId == leaderId)
            return "Un ventilador no se puede unir consigo mismo.";
        if (!channels.TryGetValue(memberId, out var member) || !channels.TryGetValue(leaderId, out var leader))
            return "Ese ventilador no existe.";
        if (member.IsLocked || leader.IsLocked)
            return "Los ventiladores bloqueados (bombas) no se pueden unir.";
        if (member.ChipId != leader.ChipId)
            return "Solo se pueden unir ventiladores del mismo sitio: de la placa con la placa, o de la gráfica con la gráfica.";
        if (groups.ContainsKey(leaderId))
            return "Ese ventilador ya está unido a otro: únelo al que manda en su grupo.";
        if (groups.Values.Contains(memberId))
            return "Este ventilador manda en un grupo: separa antes los que tiene unidos.";
        return null;
    }

    /// <summary>Miembros de cada grupo, por líder.</summary>
    public static ILookup<string, string> MembersByLeader(IReadOnlyDictionary<string, string> groups) =>
        groups.ToLookup(g => g.Value, g => g.Key);
}
