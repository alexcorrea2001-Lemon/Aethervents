using Microsoft.Win32;

namespace Aethervents.UI.Services;

/// <summary>Inicio con Windows para el usuario actual, sin permisos de administrador.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Aethervents";

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled && Environment.ProcessPath is { } path)
            key.SetValue(ValueName, $"\"{path}\" --bandeja");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
