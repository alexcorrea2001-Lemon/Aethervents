using System.Windows;
using Aethervents.UI.Services;
using Microsoft.Win32;

namespace Aethervents.UI.ViewModels;

// Ajustes: copia de los ajustes en un archivo (M2).
public sealed partial class SettingsViewModel
{
    private const string BackupFilter = "Copia de Aethervents (*.json)|*.json";
    private bool _backupBusy;
    private string _backupMessage = "";
    private bool _backupFailed;

    public RelayCommand SaveBackupCommand => _saveBackup ??= new RelayCommand(_ => _ = SaveBackupAsync(), _ => !_backupBusy);
    private RelayCommand? _saveBackup;

    public RelayCommand RestoreBackupCommand => _restoreBackup ??= new RelayCommand(_ => _ = RestoreBackupAsync(), _ => !_backupBusy);
    private RelayCommand? _restoreBackup;

    public string BackupMessage
    {
        get => _backupMessage;
        private set
        {
            if (Set(ref _backupMessage, value))
                OnPropertyChanged(nameof(HasBackupMessage));
        }
    }

    public bool HasBackupMessage => BackupMessage.Length > 0;
    public bool BackupFailed { get => _backupFailed; private set => Set(ref _backupFailed, value); }

    private async Task SaveBackupAsync()
    {
        var dialog = new SaveFileDialog
        {
            FileName = $"Aethervents ajustes {DateTime.Now:yyyy-MM-dd}.json",
            Filter = BackupFilter,
            DefaultExt = ".json",
        };
        if (dialog.ShowDialog() != true)
            return;
        SetBackupBusy(true);
        var (ok, message) = await BackupService.SaveAsync(dialog.FileName, AppVersion);
        BackupFailed = !ok;
        BackupMessage = message;
        SetBackupBusy(false);
    }

    private async Task RestoreBackupAsync()
    {
        var dialog = new OpenFileDialog { Filter = BackupFilter };
        if (dialog.ShowDialog() != true)
            return;
        if (BackupService.Read(dialog.FileName, out var error) is not { } backup)
        {
            BackupFailed = true;
            BackupMessage = error ?? "No se pudo leer la copia.";
            return;
        }
        string what = backup.Service is null ? "la apariencia y los nombres" : "tus curvas, los modos de los ventiladores, las luces, los nombres y la apariencia";
        if (MessageBox.Show($"Copia del {backup.CreatedAt.LocalDateTime:d 'de' MMMM 'de' yyyy, H:mm} (versión {backup.AppVersion}).\n\n"
                + $"Se cambiarán {what} por los de la copia. Lo que tienes ahora se guarda aparte.\n\n¿Recuperar esta copia?",
                "Recuperar ajustes", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        SetBackupBusy(true);
        var (ok, message) = await BackupService.RestoreAsync(backup, AppVersion);
        SetBackupBusy(false);
        BackupFailed = !ok;
        BackupMessage = message;
        if (!ok)
            return;
        // Esta pantalla enseñaba los ajustes de antes: se abre otra vez con los recuperados.
        MessageBox.Show(message, "Recuperar ajustes", MessageBoxButton.OK, MessageBoxImage.Information);
        MainViewModel.Current?.ReloadSection();
    }

    private void SetBackupBusy(bool busy)
    {
        _backupBusy = busy;
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private static string AppVersion => ReadVersion();
}
