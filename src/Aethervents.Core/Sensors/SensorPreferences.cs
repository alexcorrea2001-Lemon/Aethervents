namespace Aethervents.Core.Sensors;

/// <summary>Función de un ventilador, elegida por el usuario.</summary>
public enum FanRole
{
    /// <summary>Sin clasificar (valor inicial).</summary>
    Unspecified,
    /// <summary>Ventilador de la caja.</summary>
    Case,
    /// <summary>Ventilador de la CPU o del radiador.</summary>
    Cpu,
    /// <summary>Bomba de refrigeración líquida. Solo se monitoriza, nunca se controlará.</summary>
    Pump,
    /// <summary>Cabezal sin nada conectado: no se muestra en el Dashboard.</summary>
    Unused,
}

/// <summary>
/// Personalización de sensores del usuario: nombres propios, visibilidad y función de cada ventilador.
/// Se guarda en %AppData%\Aethervents\sensors.json. Los sensores se identifican por su Id, que es estable.
/// </summary>
public sealed class SensorPreferences
{
    /// <summary>Id del sensor → nombre elegido.</summary>
    public Dictionary<string, string> Names { get; set; } = [];

    /// <summary>Id del sensor → true si se ha forzado a mostrar, false si se ha forzado a ocultar.</summary>
    public Dictionary<string, bool> Visibility { get; set; } = [];

    /// <summary>Id del ventilador → su función.</summary>
    public Dictionary<string, FanRole> FanRoles { get; set; } = [];

    public const int MaxNameLength = 40;

    /// <summary>Quita entradas vacías y recorta los nombres, por si el archivo se editó a mano.</summary>
    public void Normalize()
    {
        Names ??= [];
        Visibility ??= [];
        FanRoles ??= [];

        foreach (var (id, name) in Names.ToArray())
        {
            string clean = CleanName(name);
            if (string.IsNullOrEmpty(id) || clean.Length == 0)
                Names.Remove(id);
            else if (clean != name)
                Names[id] = clean;
        }
        foreach (var (id, role) in FanRoles.ToArray())
            if (string.IsNullOrEmpty(id) || role == FanRole.Unspecified || !Enum.IsDefined(role))
                FanRoles.Remove(id);
    }

    public static string CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > MaxNameLength ? clean[..MaxNameLength].TrimEnd() : clean;
    }

    public FanRole RoleOf(string sensorId) =>
        FanRoles.TryGetValue(sensorId, out var role) ? role : FanRole.Unspecified;

    /// <summary>
    /// Nombre para mostrar: el elegido por el usuario o, si no hay, el del sensor en español (<see cref="SensorNames"/>).
    /// El sensor de control de un ventilador («Fan #2» con tipo Control) toma el nombre de su ventilador
    /// más « (control)», para no confundirlos en la lista.
    /// </summary>
    public string DisplayName(string sensorId, string defaultName, SensorKind kind)
    {
        if (Names.TryGetValue(sensorId, out var name))
            return name;

        if (kind == SensorKind.Control && PairedFanId(sensorId) is { } fanId)
            return (Names.TryGetValue(fanId, out var fanName) ? fanName : defaultName) + " (control)";

        return SensorNames.Spanish(defaultName, kind);
    }

    /// <summary>Si el sensor debe verse: lo forzado por el usuario o, si no, lo que diga la regla de ruido.</summary>
    public bool IsVisible(string sensorId, bool isNoise) =>
        Visibility.TryGetValue(sensorId, out var visible) ? visible : !isNoise;

    /// <summary>Guarda la visibilidad elegida; si coincide con la que ya daría la regla, no guarda nada.</summary>
    public void SetVisible(string sensorId, bool visible, bool isNoise)
    {
        if (visible == !isNoise)
            Visibility.Remove(sensorId);
        else
            Visibility[sensorId] = visible;
    }

    public void SetName(string sensorId, string? name)
    {
        string clean = CleanName(name);
        if (clean.Length == 0)
            Names.Remove(sensorId);
        else
            Names[sensorId] = clean;
    }

    public void SetRole(string sensorId, FanRole role)
    {
        if (role == FanRole.Unspecified)
            FanRoles.Remove(sensorId);
        else
            FanRoles[sensorId] = role;
    }

    /// <summary>«/lpc/nct6798d/0/control/1» → «/lpc/nct6798d/0/fan/1».</summary>
    public static string? PairedFanId(string controlId)
    {
        const string control = "/control/";
        int i = controlId.LastIndexOf(control, StringComparison.Ordinal);
        return i < 0 ? null : string.Concat(controlId.AsSpan(0, i), "/fan/", controlId.AsSpan(i + control.Length));
    }
}
