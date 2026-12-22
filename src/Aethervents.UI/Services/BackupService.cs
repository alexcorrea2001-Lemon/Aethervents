using System.Text;
using Aethervents.Core;
using Aethervents.Core.Backup;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;

namespace Aethervents.UI.Services;

/// <summary>M2: guarda los ajustes de la app y del servicio en un archivo, y los recupera.</summary>
public static class BackupService
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    /// <returns>El mensaje para el usuario y si salió bien.</returns>
    public static async Task<(bool Ok, string Message)> SaveAsync(string file, string version)
    {
        var service = await GetServiceAsync();
        try
        {
            Write(file, service, version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, "No se pudo guardar la copia: " + ex.Message);
        }
        if (service is null)
            return (false, "El servicio no responde: la copia solo lleva la apariencia y los nombres. Inicia el servicio y vuelve a guardarla para incluir curvas y luces.");
        return (true, service.Fans is null
            ? "Copia guardada, con las luces y la apariencia. Sin curvas: ahora no hay ventiladores que controlar."
            : "Copia guardada: curvas, modos de los ventiladores, luces, nombres y apariencia.");
    }

    /// <summary>Lee y comprueba una copia sin aplicar nada.</summary>
    public static SettingsBackup? Read(string file, out string? error)
    {
        try
        {
            if (new FileInfo(file).Length > SettingsBackup.MaxBytes)
            {
                error = "Este archivo no es una copia de los ajustes de Aethervents.";
                return null;
            }
            return SettingsBackup.Parse(File.ReadAllText(file), out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "No se pudo leer el archivo: " + ex.Message;
            return null;
        }
    }

    public static async Task<(bool Ok, string Message)> RestoreAsync(SettingsBackup backup, string version)
    {
        // Lo de ahora se guarda antes, por si hay que volver atrás. Si no se puede, no se sigue.
        var current = await GetServiceAsync();
        if (backup.Service is not null && current is null)
            return (false, "El servicio no responde, así que no se ha cambiado nada. Inícialo y vuelve a intentarlo.");
        try
        {
            Write(AetherventsPaths.PreviousSettingsFile, current, version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, "No se pudieron guardar los ajustes de ahora, así que no se ha cambiado nada: " + ex.Message);
        }

        if (backup.Service is { } service)
        {
            // Sin ventiladores que controlar en este equipo, se recupera lo demás.
            if (current!.Fans is null)
                service = service with { Fans = null };
            try
            {
                var response = await IpcClient.SendAsync(IpcMessageTypes.BackupSet,
                    IpcPayload.From(service, AetherventsJson.Default.ServiceBackup), Timeout);
                if (!response.Ok)
                    return (false, "No se ha cambiado nada: " + response.Error);
            }
            catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
            {
                return (false, "El servicio no respondió a tiempo. Comprueba tus curvas y vuelve a intentarlo.");
            }
        }

        if (backup.Sensors is { } sensors)
            SensorPreferencesService.Instance.Replace(sensors);
        if (backup.Ui is { } ui)
        {
            ui.OpenRgbPath = App.UiSettings.OpenRgbPath;
            ui.FirstRunDone = true;
            try
            {
                App.UiStore.Save(ui);
                StartupRegistration.Set(ui.StartWithWindows);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (false, "Curvas y luces recuperadas, pero no se pudo guardar la apariencia: " + ex.Message);
            }
            App.UiSettings = ui;
            ThemeManager.Apply(ui);
        }
        return (true, "Ajustes recuperados. Los de antes están guardados en:\n" + AetherventsPaths.PreviousSettingsFile);
    }

    private static void Write(string file, ServiceBackup? service, string version)
    {
        var backup = SettingsBackup.Create(version, DateTimeOffset.Now, App.UiSettings, SensorPreferencesService.Instance.Current, service);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, backup.ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static async Task<ServiceBackup?> GetServiceAsync()
    {
        try
        {
            var response = await IpcClient.SendAsync(IpcMessageTypes.BackupGet, null, Timeout);
            return response.Ok ? IpcPayload.Read(response.Payload, AetherventsJson.Default.ServiceBackup) : null;
        }
        catch (Exception ex) when (ex is IOException or IpcException or OperationCanceledException or TimeoutException)
        {
            return null;
        }
    }
}
