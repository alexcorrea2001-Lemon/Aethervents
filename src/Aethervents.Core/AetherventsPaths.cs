namespace Aethervents.Core;

/// <summary>Rutas de los archivos de Aethervents.</summary>
public static class AetherventsPaths
{
    private const string Folder = "Aethervents";

    /// <summary>Ajustes de la interfaz del usuario actual.</summary>
    public static string UiSettingsFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Folder, "ui.json");

    /// <summary>Nombres, visibilidad y funciones de los sensores del usuario actual.</summary>
    public static string SensorPreferencesFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Folder, "sensors.json");

    /// <summary>Datos de ventiladores del servicio (bombas reconocidas), comunes al equipo.</summary>
    public static string FanServiceFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Folder, "fans.json");

    /// <summary>Ajustes de iluminación del servicio, comunes al equipo.</summary>
    public static string LightingServiceFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Folder, "lighting.json");

    /// <summary>Perfiles y reglas por juego del servicio, comunes al equipo.</summary>
    public static string ProfilesServiceFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Folder, "profiles.json");

    /// <summary>Ajustes del servicio, comunes al equipo.</summary>
    public static string ServiceSettingsFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Folder, "service.json");
}
