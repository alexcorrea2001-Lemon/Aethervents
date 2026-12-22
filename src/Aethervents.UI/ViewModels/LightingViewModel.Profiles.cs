using System.Collections.ObjectModel;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.ViewModels;

/// <summary>I6: una combinación guardada del dispositivo abierto, con sus botones.</summary>
public sealed record LedProfileItem(string Name, RelayCommand LoadCommand, RelayCommand DeleteCommand);

// Iluminación: combinaciones de colores por LED guardadas con nombre (I6).
public sealed partial class LightingViewModel
{
    private string _ledProfileName = "";
    private string _ledProfilesKey = "";

    public ObservableCollection<LedProfileItem> LedProfiles { get; } = [];
    public bool HasLedProfiles => LedProfiles.Count > 0;
    public int LedProfileNameLength => LightingSettings.MaxProfileName;

    /// <summary>«Deshacer» tras borrar una combinación.</summary>
    public UndoBar Undo { get; } = new();

    public string LedProfileName
    {
        get => _ledProfileName;
        set => Set(ref _ledProfileName, value);
    }

    public RelayCommand SaveLedProfileCommand => _saveLedProfile ??= new RelayCommand(_ => SaveLedProfile(),
        _ => !string.IsNullOrWhiteSpace(_ledProfileName) && LedCells.Any(c => !c.IsOff));
    private RelayCommand? _saveLedProfile;

    private void SaveLedProfile()
    {
        if (_editingDevice is not { } row)
            return;
        if (_settings.SaveLedProfile(row.Key, _ledProfileName, _settings.EffectFor(row.Key).Leds) is { } error)
        {
            Error = error;
            return;
        }
        LedProfileName = "";
        RefreshLedProfiles();
        Edited(immediate: true);
    }

    private void LoadLedProfile(string deviceKey, string name)
    {
        _settings.LoadLedProfile(deviceKey, name);
        LoadEditor();
        RefreshLedCells();
        Edited(immediate: true);
    }

    private void DeleteLedProfile(string deviceKey, string name)
    {
        var deleted = _settings.LedProfilesFor(deviceKey).FirstOrDefault(p => p.Name == name);
        _settings.DeleteLedProfile(deviceKey, name);
        RefreshLedProfiles();
        Edited(immediate: true);
        if (deleted is not null)
            Undo.Show($"Combinación «{name}» eliminada", () =>
            {
                Error = _settings.SaveLedProfile(deviceKey, deleted.Name, deleted.Leds);
                RefreshLedProfiles();
                Edited(immediate: true);
            });
    }

    /// <summary>Rehace la lista solo si ha cambiado.</summary>
    private void RefreshLedProfiles()
    {
        string? device = _editingDevice?.Key;
        var names = device is null ? [] : _settings.LedProfilesFor(device).Select(p => p.Name).ToArray();
        string key = device + "\n" + string.Join('\n', names);
        if (key == _ledProfilesKey)
            return;
        _ledProfilesKey = key;
        LedProfiles.Clear();
        foreach (var name in names)
            LedProfiles.Add(new LedProfileItem(name,
                new RelayCommand(_ => LoadLedProfile(device!, name)), new RelayCommand(_ => DeleteLedProfile(device!, name))));
        OnPropertyChanged(nameof(HasLedProfiles));
    }
}
