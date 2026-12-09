using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Aethervents.Core.Settings;

/// <summary>
/// Guarda y carga un archivo de ajustes JSON.
/// La escritura es atómica (archivo temporal y reemplazo) y un archivo dañado no impide arrancar:
/// se aparta con otro nombre y se usan los valores predeterminados.
/// </summary>
public sealed class JsonSettingsStore<T> where T : class, new()
{
    private readonly JsonTypeInfo<T> _typeInfo;
    private readonly Action<T>? _normalize;

    public JsonSettingsStore(string path, JsonTypeInfo<T> typeInfo, Action<T>? normalize = null)
    {
        FilePath = path;
        _typeInfo = typeInfo;
        _normalize = normalize;
    }

    public string FilePath { get; }

    /// <summary>Ruta del último archivo dañado que se apartó, si lo hubo.</summary>
    public string? LastCorruptBackup { get; private set; }

    public T Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return Fresh();

            var value = JsonSerializer.Deserialize(File.ReadAllText(FilePath), _typeInfo) ?? new T();
            _normalize?.Invoke(value);
            return value;
        }
        catch (JsonException)
        {
            SetAsideCorruptFile();
            return Fresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fresh();
        }
    }

    public void Save(T value)
    {
        _normalize?.Invoke(value);
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, _typeInfo));
        File.Move(temp, FilePath, overwrite: true);
    }

    private T Fresh()
    {
        var value = new T();
        _normalize?.Invoke(value);
        return value;
    }

    private void SetAsideCorruptFile()
    {
        try
        {
            var backup = $"{FilePath}.danado-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(FilePath, backup, overwrite: true);
            LastCorruptBackup = backup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Si no se puede apartar, se sigue con los valores predeterminados.
        }
    }
}
