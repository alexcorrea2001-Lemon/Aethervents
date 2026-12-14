namespace Aethervents.Core.Settings;

/// <summary>Una tarjeta del Inicio y si se muestra.</summary>
public sealed class DashboardCard
{
    public string Id { get; set; } = "";
    public bool Visible { get; set; } = true;
}

/// <summary>
/// Qué se ve en el Inicio y en qué orden. Se guarda con los ajustes de la interfaz (ui.json).
/// Las tarjetas grandes (CPU y GPU) van en la fila de arriba y las pequeñas debajo; el orden
/// se respeta dentro de cada fila.
/// </summary>
public sealed class DashboardLayout
{
    public const string Cpu = "cpu";
    public const string Gpu = "gpu";
    public const string Memory = "memory";
    public const string Fans = "fans";
    public const string Storage = "storage";
    public const string Lighting = "lighting";
    public const string Profile = "profile";

    /// <summary>Todas las tarjetas, en el orden de fábrica.</summary>
    public static IReadOnlyList<string> DefaultOrder { get; } = [Cpu, Gpu, Memory, Fans, Storage, Lighting, Profile];

    public List<DashboardCard> Cards { get; set; } = [];

    /// <summary>Gráficas de temperatura de los últimos 5 minutos en las tarjetas de CPU y GPU.</summary>
    public bool ShowCharts { get; set; } = true;

    /// <summary>Selector rápido del modo de los ventiladores en su tarjeta.</summary>
    public bool ShowFanQuickControl { get; set; } = true;

    public static bool IsLarge(string id) => id is Cpu or Gpu;

    public static string Title(string id) => id switch
    {
        Cpu => "Procesador",
        Gpu => "Tarjeta gráfica",
        Memory => "Memoria",
        Fans => "Ventiladores",
        Storage => "Almacenamiento",
        Lighting => "Iluminación",
        Profile => "Perfil",
        _ => id,
    };

    /// <summary>Quita repetidas y desconocidas, y añade al final las que falten (visibles).</summary>
    public void Normalize()
    {
        Cards ??= [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Cards = Cards
            .Where(c => c is not null && DefaultOrder.Contains(c.Id) && seen.Add(c.Id))
            .ToList();
        foreach (var id in DefaultOrder)
            if (seen.Add(id))
                Cards.Add(new DashboardCard { Id = id });
    }

    public bool IsVisible(string id) => Cards.FirstOrDefault(c => c.Id == id)?.Visible ?? true;

    public void SetVisible(string id, bool visible)
    {
        if (Cards.FirstOrDefault(c => c.Id == id) is { } card)
            card.Visible = visible;
    }

    /// <summary>Mueve una tarjeta un puesto (−1 arriba, +1 abajo) dentro de su fila (grandes o pequeñas).</summary>
    public bool Move(string id, int delta)
    {
        int index = Cards.FindIndex(c => c.Id == id);
        if (index < 0 || delta == 0)
            return false;
        bool large = IsLarge(id);
        int step = Math.Sign(delta);
        for (int j = index + step; j >= 0 && j < Cards.Count; j += step)
        {
            if (IsLarge(Cards[j].Id) != large)
                continue;
            (Cards[index], Cards[j]) = (Cards[j], Cards[index]);
            return true;
        }
        return false;
    }

    /// <summary>Tarjetas visibles de una fila, en orden.</summary>
    public IReadOnlyList<string> VisibleIn(bool large) =>
        Cards.Where(c => c.Visible && IsLarge(c.Id) == large).Select(c => c.Id).ToArray();

    /// <summary>Vuelve al diseño de fábrica.</summary>
    public void Reset()
    {
        Cards = DefaultOrder.Select(id => new DashboardCard { Id = id }).ToList();
        ShowCharts = true;
        ShowFanQuickControl = true;
    }
}
