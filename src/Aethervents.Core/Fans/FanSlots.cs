namespace Aethervents.Core.Fans;

/// <summary>
/// Conectores de la placa sin nada enchufado: los que no han girado nunca desde que arrancó el servicio
/// (ni ellos ni los unidos a ellos). Los de la gráfica nunca cuentan como vacíos: paran en reposo.
/// </summary>
public static class FanSlots
{
    public static bool IsEmpty(FanChannelInfo leader, IEnumerable<FanChannelInfo> members) =>
        !leader.IsGpu && !leader.EverSpun && leader.Rpm is null or 0f && members.All(m => !m.EverSpun);

    /// <summary>Cuántos ventiladores (cabezas de grupo, sin bloquear y con algo conectado) siguen el modo general.</summary>
    public static int Followers(IReadOnlyCollection<FanChannelInfo> channels)
    {
        var members = channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
        return channels.Count(c => c.GroupLeader is null && c.Mode == FanMode.Auto && c.LockReason is null
                                   && !IsEmpty(c, members[c.ControlId]));
    }
}
