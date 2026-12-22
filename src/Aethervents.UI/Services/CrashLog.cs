using System.Windows;
using Aethervents.Core;

namespace Aethervents.UI.Services;

/// <summary>
/// Apunta los errores que nadie ha controlado en %AppData%\Aethervents\errores.log. Sin esto, si la app se cerraba sola
/// no quedaba ningún rastro para arreglarlo. No los oculta: la app se comporta igual que antes.
/// </summary>
public static class CrashLog
{
    private const long MaxBytes = 256 * 1024;

    public static void Attach(Application app)
    {
        app.DispatcherUnhandledException += (_, e) => Write("Interfaz", e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Write("En segundo plano", e.Exception);
    }

    private static void Write(string where, Exception ex)
    {
        try
        {
            string file = AetherventsPaths.CrashLogFile;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (File.Exists(file) && new FileInfo(file).Length > MaxBytes)
                File.Delete(file);
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} · {where}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException)
        {
            // No se puede apuntar: no hay nada más que hacer.
        }
    }
}
