using Aethervents.Core;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;

namespace Aethervents.UI.Services;

/// <summary>
/// Nombres, visibilidad y funciones de los sensores. Se carga la primera vez que se necesita
/// y se guarda cuando el usuario termina de editar, no en cada tecla.
/// </summary>
public sealed class SensorPreferencesService
{
    private static readonly Lazy<SensorPreferencesService> s_instance = new(() => new SensorPreferencesService());

    private readonly JsonSettingsStore<SensorPreferences> _store = new(
        AetherventsPaths.SensorPreferencesFile, SettingsJson.Default.SensorPreferences, p => p.Normalize());

    private SensorPreferencesService() => Current = _store.Load();

    public static SensorPreferencesService Instance => s_instance.Value;

    public SensorPreferences Current { get; private set; }

    /// <summary>Pone los nombres y la visibilidad de una copia de ajustes, y los guarda.</summary>
    public void Replace(SensorPreferences preferences)
    {
        Current = preferences;
        Save();
    }

    public void Save()
    {
        try
        {
            _store.Save(Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sin permiso de escritura: los cambios valen hasta cerrar la aplicación.
        }
    }
}
