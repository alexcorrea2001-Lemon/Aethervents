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

    /// <summary>Últimos avisos del usuario actual.</summary>
    public static string AlertLogFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Folder, "alerts.json");

    /// <summary>Errores no controlados de la app, para poder arreglarlos.</summary>
    public static string CrashLogFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Folder, "errores.log");

    /// <summary>Los ajustes de antes de recuperar una copia, por si hay que volver atrás.</summary>
    public static string PreviousSettingsFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Folder, "ajustes-anteriores.json");

    /// <summary>Carpeta del servicio, común al equipo: solo la cambian SYSTEM y los administradores.</summary>
    public static string ServiceDataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Folder);

    /// <summary>Datos de ventiladores del servicio (bombas reconocidas), comunes al equipo.</summary>
    public static string FanServiceFile =>
        Path.Combine(ServiceDataFolder, "fans.json");

    /// <summary>Ajustes de iluminación del servicio, comunes al equipo.</summary>
    public static string LightingServiceFile =>
        Path.Combine(ServiceDataFolder, "lighting.json");

    /// <summary>Historial largo de sensores (un archivo por día), común al equipo.</summary>
    public static string HistoryFolder =>
        Path.Combine(ServiceDataFolder, "history");

    /// <summary>Lista «Actividad»: lo que ha hecho el servicio, común al equipo.</summary>
    public static string ActivityFile =>
        Path.Combine(ServiceDataFolder, "activity.json");

    /// <summary>Ajustes del servicio, comunes al equipo.</summary>
    public static string ServiceSettingsFile =>
        Path.Combine(ServiceDataFolder, "service.json");
}
