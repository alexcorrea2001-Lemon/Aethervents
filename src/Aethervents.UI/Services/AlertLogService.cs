using System.IO;
using Aethervents.Core;
using Aethervents.Core.Alerts;
using Aethervents.Core.Json;
using Aethervents.Core.Settings;

namespace Aethervents.UI.Services;

/// <summary>Los últimos avisos que han salido, guardados en %AppData%\Aethervents\alerts.json.</summary>
public static class AlertLogService
{
    private static readonly JsonSettingsStore<AlertLog> Store =
        new(AetherventsPaths.AlertLogFile, SettingsJson.Default.AlertLog, l => l.Normalize());

    private static AlertLog? s_current;

    public static AlertLog Current => s_current ??= Store.Load();

    public static void Add(Alert alert)
    {
        Current.Add(alert, DateTimeOffset.UtcNow);
        Save();
    }

    public static void Clear()
    {
        Current.Entries.Clear();
        Save();
    }

    private static void Save()
    {
        try
        {
            Store.Save(Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Si no se puede guardar, la lista sigue en memoria hasta cerrar la app.
        }
    }
}
