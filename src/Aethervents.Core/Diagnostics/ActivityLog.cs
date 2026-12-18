namespace Aethervents.Core.Diagnostics;

/// <summary>Algo que hizo el servicio: una bomba reconocida, un ventilador que volvió a la BIOS, OpenRGB conectado…</summary>
public sealed record ActivityEntry(DateTimeOffset At, string Text);

/// <summary>
/// D3: lo que ha pasado, del más nuevo al más viejo, para la lista «Actividad» y el diagnóstico. Lo guarda el servicio
/// en %ProgramData%\Aethervents\activity.json. Lo mismo dicho seguido en menos de 10 minutos no se repite.
/// </summary>
public sealed class ActivityLog
{
    public const int Max = 100;
    private static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(10);

    public List<ActivityEntry> Entries { get; set; } = [];

    /// <summary>Añade un suceso. Devuelve false si es igual al último y de hace menos de 10 minutos.</summary>
    public bool Add(string text, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        if (Entries.Count > 0 && Entries[0].Text == text && at - Entries[0].At < RepeatAfter)
            return false;
        Entries.Insert(0, new ActivityEntry(at, text.Trim()));
        Normalize();
        return true;
    }

    public void Normalize()
    {
        Entries = (Entries ?? []).Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Text))
            .OrderByDescending(e => e.At).Take(Max).ToList();
    }
}
