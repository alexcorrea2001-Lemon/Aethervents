namespace Aethervents.Core.Settings;

public enum AppTheme
{
    Dark,
    Light,
}

public enum CloseBehavior
{
    MinimizeToTray,
    Exit,
}

/// <summary>
/// Ajustes de la interfaz. Son de cada usuario y se guardan en %AppData%\Aethervents\ui.json.
/// </summary>
public sealed class UiSettings
{
    public const string DefaultAccent = "#2B8CF0";

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>Color de acento en formato #RRGGBB. No afecta a los colores de alertas ni de temperaturas.</summary>
    public string AccentColor { get; set; } = DefaultAccent;

    public bool Animations { get; set; } = true;

    /// <summary>Código de idioma de la interfaz: "es" o "en".</summary>
    public string Language { get; set; } = "es";

    public bool StartWithWindows { get; set; }

    public CloseBehavior CloseBehavior { get; set; } = CloseBehavior.MinimizeToTray;

    public bool Notifications { get; set; } = true;

    /// <summary>Cuándo avisar: umbrales y qué avisos están encendidos.</summary>
    public Aethervents.Core.Alerts.AlertSettings Alerts { get; set; } = new();

    /// <summary>
    /// Ruta de OpenRGB.exe. Si la iluminación está activa y OpenRGB no responde, la app lo abre
    /// (minimizado y con su servidor). Lo abre la app y no el servicio: así se ejecuta con el usuario y no como sistema.
    /// </summary>
    public string? OpenRgbPath { get; set; }

    /// <summary>Ya se ha hecho (o saltado) la guía de primeros pasos: no vuelve a salir sola.</summary>
    public bool FirstRunDone { get; set; }

    /// <summary>Qué se ve en el Inicio y en qué orden.</summary>
    public DashboardLayout Dashboard { get; set; } = new();

    /// <summary>Corrige valores fuera de rango o mal formados.</summary>
    public void Normalize()
    {
        if (!ColorHex.IsValid(AccentColor))
            AccentColor = DefaultAccent;
        AccentColor = AccentColor.ToUpperInvariant();

        if (Language is not ("es" or "en"))
            Language = "es";

        if (!Enum.IsDefined(Theme))
            Theme = AppTheme.Dark;

        if (!Enum.IsDefined(CloseBehavior))
            CloseBehavior = CloseBehavior.MinimizeToTray;

        Alerts ??= new Aethervents.Core.Alerts.AlertSettings();
        Alerts.Normalize();

        Dashboard ??= new DashboardLayout();
        Dashboard.Normalize();
    }
}
