namespace Aethervents.Core.Lighting;

/// <summary>
/// Qué OpenRGB abrir: el que el usuario ya usa (ruta guardada) y, si no hay, la copia que trae el instalador
/// en <c>…\Aethervents\OpenRGB</c>, al lado de la carpeta de la aplicación.
/// </summary>
public static class OpenRgbLocator
{
    public static string Bundled(string appDirectory) =>
        Path.GetFullPath(Path.Combine(appDirectory, "..", "OpenRGB", "OpenRGB.exe"));

    public static string? Choose(string? saved, string bundled, Func<string, bool> exists)
    {
        if (!string.IsNullOrEmpty(saved) && exists(saved))
            return saved;
        return exists(bundled) ? bundled : null;
    }
}
