using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Backup;

/// <summary>Lo que guarda el servicio. Cada parte puede faltar (por ejemplo, sin chip de ventiladores no hay <see cref="Fans"/>).</summary>
/// <remarks>Qué ventilador es la bomba no va en la copia: lo decide cada equipo, y quitar esa protección pide administrador.</remarks>
public sealed record ServiceBackup(ServiceSettings? Settings, FanServiceData? Fans, LightingSettings? Lighting);

/// <summary>M2: copia de los ajustes en un archivo, para recuperarlos al formatear o cambiar de equipo.</summary>
public sealed class SettingsBackup
{
    public const string ExpectedKind = "aethervents-ajustes";
    public const int CurrentFormat = 1;
    /// <summary>Una copia de verdad ocupa unos pocos KB.</summary>
    public const int MaxBytes = 1024 * 1024;

    public string? Kind { get; set; }
    public int Format { get; set; }
    public string? AppVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public UiSettings? Ui { get; set; }
    public SensorPreferences? Sensors { get; set; }
    public ServiceBackup? Service { get; set; }

    public static SettingsBackup Create(string version, DateTimeOffset now, UiSettings ui, SensorPreferences sensors, ServiceBackup? service)
    {
        // Copia propia: se quita la ruta de OpenRGB sin tocar los ajustes en uso.
        var ownUi = JsonSerializer.Deserialize(JsonSerializer.Serialize(ui, SettingsJson.Default.UiSettings), SettingsJson.Default.UiSettings)!;
        ownUi.OpenRgbPath = null;
        return new SettingsBackup
        {
            Kind = ExpectedKind,
            Format = CurrentFormat,
            AppVersion = version,
            CreatedAt = now,
            Ui = ownUi,
            Sensors = sensors,
            Service = service,
        };
    }

    public string ToJson() => JsonSerializer.Serialize(this, SettingsJson.Default.SettingsBackup);

    /// <summary>Lee una copia y corrige lo que esté fuera de rango. Devuelve null y el motivo si no vale.</summary>
    public static SettingsBackup? Parse(string json, out string? error)
    {
        SettingsBackup? backup = null;
        try
        {
            backup = JsonSerializer.Deserialize(json, SettingsJson.Default.SettingsBackup);
        }
        catch (JsonException)
        {
            // No es JSON, o no con esta forma.
        }
        if (backup is null || backup.Kind != ExpectedKind || backup.Format < 1)
        {
            error = "Este archivo no es una copia de los ajustes de Aethervents.";
            return null;
        }
        if (backup.Format > CurrentFormat)
        {
            error = "Esta copia es de una versión más nueva de Aethervents: actualiza la aplicación y vuelve a intentarlo.";
            return null;
        }

        if (backup.Ui is { } ui)
        {
            ui.Normalize();
            ui.OpenRgbPath = null; // apunta a un programa que la app abre: nunca se toma de un archivo
        }
        backup.Sensors?.Normalize();
        backup.Service?.Settings?.Normalize();
        backup.Service?.Fans?.Normalize();
        backup.Service?.Lighting?.Normalize();
        error = null;
        return backup;
    }
}
