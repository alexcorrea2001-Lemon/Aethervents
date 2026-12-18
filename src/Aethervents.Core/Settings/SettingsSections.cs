namespace Aethervents.Core.Settings;

/// <summary>Un bloque de la pantalla Ajustes: se elige en la columna de la izquierda.</summary>
public sealed record SettingsSection(string Id, string Title, string Glyph, string Description);

/// <summary>C7: los bloques de Ajustes, en el orden en que salen.</summary>
public static class SettingsSections
{
    public const string General = "general";
    public const string Alerts = "avisos";
    public const string Sensors = "sensores";
    public const string Log = "registro";
    public const string About = "acerca";

    public static IReadOnlyList<SettingsSection> All { get; } =
    [
        new(General, "General", "\uE713", "Aspecto de la aplicación y qué hace al iniciar y al cerrar."),
        new(Alerts, "Avisos", "\uEA8F", "Cuándo te avisa Aethervents y los últimos avisos que han salido."),
        new(Sensors, "Sensores", "\uE9D2", "Cada cuánto se leen los sensores."),
        new(Log, "Registro y diagnóstico", "\uE81C", "Lo que ha hecho Aethervents, lo que consume y el texto para pedir ayuda."),
        new(About, "Acerca de", "\uE946", "Versión, actualizaciones, guía de primeros pasos y privacidad."),
    ];

    /// <summary>El bloque con ese nombre, o General si no existe.</summary>
    public static SettingsSection Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];
}
