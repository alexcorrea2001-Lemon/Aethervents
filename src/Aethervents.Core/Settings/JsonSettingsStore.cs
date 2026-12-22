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

            var value = JsonSerializer.Deserialize(ReadWithRetry(), _typeInfo) ?? new T();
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
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, value, _typeInfo);
            // Hasta el disco antes de reemplazar: con un apagón justo después, el archivo podría quedar vacío.
            file.Flush(flushToDisk: true);
        }
        File.Move(temp, FilePath, overwrite: true);
    }

    /// <summary>
    /// Si otro programa (un antivirus) lo tiene abierto un instante, se espera: empezar con los valores de fábrica
    /// haría que el siguiente guardado pisara los del usuario.
    /// </summary>
    private string ReadWithRetry()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(FilePath);
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(50 * attempt);
            }
        }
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
