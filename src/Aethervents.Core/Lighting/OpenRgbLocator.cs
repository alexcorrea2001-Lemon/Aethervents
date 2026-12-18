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

    /// <summary>
    /// Argumentos para abrir OpenRGB. Aethervents lo abre oculto, solo con su servidor: «--startminimized» implica
    /// la interfaz y deja un icono en la bandeja. A petición del usuario se abre con ventana; si el oculto ya está
    /// en marcha, solo la ventana, que se conecta a él (dos servidores pelearían por el puerto 6742).
    /// </summary>
    public static string Arguments(bool visible, bool alreadyRunning) =>
        !visible ? "--server" : alreadyRunning ? "" : "--server --gui";
}
