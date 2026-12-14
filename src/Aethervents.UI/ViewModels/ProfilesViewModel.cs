using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Profiles;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Un perfil en la lista, con sus acciones (usar, actualizar, renombrar, borrar).</summary>
public sealed class ProfileRowViewModel : ObservableObject
{
    private readonly ProfilesViewModel _owner;
    private bool _isRenaming;
    private string _renameText;
    private bool _isConfirmingDelete;

    public ProfileRowViewModel(ProfilesViewModel owner, Profile profile, string summary, bool inUse, int rules)
    {
        _owner = owner;
        Profile = profile;
        Summary = summary;
        IsInUse = inUse;
        _renameText = profile.Name;
        DeleteText = rules switch
        {
            0 => $"¿Borrar «{profile.Name}»?",
            1 => $"¿Borrar «{profile.Name}» y su regla?",
            _ => $"¿Borrar «{profile.Name}» y sus {rules} reglas?",
        };
        UseCommand = new RelayCommand(_ => _owner.Apply(this));
        UpdateCommand = new RelayCommand(_ => _owner.UpdateWithNow(this));
        StartRenameCommand = new RelayCommand(_ => { RenameText = Name; IsRenaming = true; });
        ConfirmRenameCommand = new RelayCommand(_ => _owner.Rename(this));
        CancelRenameCommand = new RelayCommand(_ => IsRenaming = false);
        AskDeleteCommand = new RelayCommand(_ => IsConfirmingDelete = true);
        ConfirmDeleteCommand = new RelayCommand(_ => _owner.Delete(this));
        CancelDeleteCommand = new RelayCommand(_ => IsConfirmingDelete = false);
    }

    public Profile Profile { get; }
    public string Id => Profile.Id;
    public string Name => Profile.Name;
    public string Summary { get; }
    public bool IsInUse { get; }
    public bool IsNotInUse => !IsInUse;
    public string DeleteText { get; }

    public bool IsRenaming
    {
        get => _isRenaming;
        set
        {
            if (Set(ref _isRenaming, value))
                OnPropertyChanged(nameof(IsShowingName));
        }
    }

    public bool IsShowingName => !_isRenaming;
    public string RenameText { get => _renameText; set => Set(ref _renameText, value); }
    public bool IsConfirmingDelete { get => _isConfirmingDelete; set => Set(ref _isConfirmingDelete, value); }
    public bool IsEditing => _isRenaming || _isConfirmingDelete;

    public RelayCommand UseCommand { get; }
    public RelayCommand UpdateCommand { get; }
    public RelayCommand StartRenameCommand { get; }
    public RelayCommand ConfirmRenameCommand { get; }
    public RelayCommand CancelRenameCommand { get; }
    public RelayCommand AskDeleteCommand { get; }
    public RelayCommand ConfirmDeleteCommand { get; }
    public RelayCommand CancelDeleteCommand { get; }
}

/// <summary>Opción del desplegable de perfiles de una regla.</summary>
public sealed record ProfileOption(string Id, string Name);

/// <summary>Una regla por juego: el juego, su perfil y si está activa.</summary>
public sealed class RuleRowViewModel : ObservableObject
{
    private readonly ProfilesViewModel _owner;
    private string _profileId;
    private bool _enabled;

    public RuleRowViewModel(ProfilesViewModel owner, GameRule rule)
    {
        _owner = owner;
        Id = rule.Id;
        Exe = rule.Exe;
        Name = rule.Name;
        _profileId = rule.ProfileId;
        _enabled = rule.Enabled;
        RemoveCommand = new RelayCommand(_ => _owner.RemoveRule(this));
    }

    public string Id { get; }
    public string Exe { get; }
    public string Name { get; }
    public RelayCommand RemoveCommand { get; }
    public IReadOnlyList<ProfileOption> ProfileOptions => _owner.ProfileOptions;

    public string ProfileId
    {
        get => _profileId;
        set
        {
            // Al cambiar la lista de perfiles, el desplegable manda un null que no es una elección.
            if (value is null || !Set(ref _profileId, value))
                return;
            _owner.RulesChanged();
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (Set(ref _enabled, value))
                _owner.RulesChanged();
        }
    }

    public GameRule ToRule() => new() { Id = Id, Exe = Exe, Name = Name, ProfileId = _profileId, Enabled = _enabled };
}

/// <summary>Qué temperatura mira una regla.</summary>
public sealed record SourceOption(LightingSource Value, string Name);

/// <summary>Una regla por temperatura: qué mira, a cuántos grados y qué perfil pone.</summary>
public sealed class TempRuleRowViewModel : ObservableObject
{
    private readonly ProfilesViewModel _owner;
    private LightingSource _source;
    private string _limitText;
    private string _profileId;
    private bool _enabled;

    public TempRuleRowViewModel(ProfilesViewModel owner, TemperatureRule rule)
    {
        _owner = owner;
        Id = rule.Id;
        _source = rule.Source;
        _limitText = rule.LimitC.ToString("0", CultureInfo.InvariantCulture);
        _profileId = rule.ProfileId;
        _enabled = rule.Enabled;
        RemoveCommand = new RelayCommand(_ => _owner.RemoveTemperatureRule(this));
    }

    public string Id { get; }
    public RelayCommand RemoveCommand { get; }
    public IReadOnlyList<SourceOption> SourceOptions => ProfilesViewModel.Sources;
    public IReadOnlyList<ProfileOption> ProfileOptions => _owner.ProfileOptions;

    public LightingSource Source
    {
        get => _source;
        set
        {
            if (Set(ref _source, value))
                _owner.TemperatureRulesChanged();
        }
    }

    /// <summary>Grados escritos. Lo que no sea un número se vuelve a poner como estaba; fuera de 40 a 100 se ajusta.</summary>
    public string LimitText
    {
        get => _limitText;
        set
        {
            if (!float.TryParse((value ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float limit) || float.IsNaN(limit))
            {
                OnPropertyChanged();
                return;
            }
            string text = Math.Clamp(MathF.Round(limit), TemperatureRuleLimits.MinLimit, TemperatureRuleLimits.MaxLimit)
                .ToString("0", CultureInfo.InvariantCulture);
            bool changed = text != _limitText;
            _limitText = text;
            OnPropertyChanged();
            if (changed)
                _owner.TemperatureRulesChanged();
        }
    }

    public string ProfileId
    {
        get => _profileId;
        set
        {
            // Al cambiar la lista de perfiles, el desplegable manda un null que no es una elección.
            if (value is null || !Set(ref _profileId, value))
                return;
            _owner.TemperatureRulesChanged();
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (Set(ref _enabled, value))
                _owner.TemperatureRulesChanged();
        }
    }

    public TemperatureRule ToRule() => new()
    {
        Id = Id,
        Source = _source,
        LimitC = float.Parse(_limitText, CultureInfo.InvariantCulture),
        ProfileId = _profileId,
        Enabled = _enabled,
    };
}

/// <summary>Un programa abierto que se puede añadir como juego.</summary>
public sealed record RunningProgram(string Title, string Exe, RelayCommand AddCommand);

/// <summary>
/// Perfiles: lista de perfiles (modo de ventiladores y luces) y reglas por juego. Lo aplica el servicio; aquí solo
/// se muestra y se edita.
/// </summary>
public sealed class ProfilesViewModel : ObservableObject
{
    private static readonly TimeSpan EditHold = TimeSpan.FromSeconds(2);

    private string _inUseText = "";
    private string? _ruleText;
    private string? _error;
    private string _key = "";
    private DateTime _lastEdit = DateTime.MinValue;
    private FanCurveDef[]? _curves;
    private bool _isAdding;
    private string _newName = "";
    private bool _newFans = true;
    private bool _newLights = true;
    private bool _isPickerOpen;
    private bool _serviceUp = true;
    private ProfileOption[] _profileOptions = [];

    public static IReadOnlyList<SourceOption> Sources { get; } =
    [
        new(LightingSource.Max, "La más alta"),
        new(LightingSource.Cpu, "Procesador"),
        new(LightingSource.Gpu, "Tarjeta gráfica"),
    ];

    public ProfilesViewModel()
    {
        AddTemperatureRuleCommand = new RelayCommand(_ => AddTemperatureRule(),
            _ => TemperatureRules.Count < TemperatureRuleLimits.MaxRules && Profiles.Count > 0);
        StartNewCommand = new RelayCommand(_ =>
        {
            NewName = $"Perfil {Profiles.Count + 1}";
            NewFans = true;
            NewLights = true;
            IsAdding = true;
        }, _ => Profiles.Count < ProfileLimits.MaxProfiles);
        SaveNewCommand = new RelayCommand(async _ => await SaveNewAsync());
        CancelNewCommand = new RelayCommand(_ => IsAdding = false);
        OpenPickerCommand = new RelayCommand(_ =>
        {
            LoadRunningPrograms();
            IsPickerOpen = true;
        }, _ => Rules.Count < ProfileLimits.MaxRules && Profiles.Count > 0);
        BrowseCommand = new RelayCommand(_ => Browse());
    }

    // ---------- Estado ----------

    public string InUseText { get => _inUseText; private set => Set(ref _inUseText, value); }

    /// <summary>«Lo puso la regla de Elden Ring» cuando manda una regla.</summary>
    public string? RuleText
    {
        get => _ruleText;
        private set
        {
            if (Set(ref _ruleText, value))
                OnPropertyChanged(nameof(HasRuleText));
        }
    }

    public bool HasRuleText => !string.IsNullOrEmpty(_ruleText);

    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    public bool ServiceUp
    {
        get => _serviceUp;
        private set
        {
            if (Set(ref _serviceUp, value))
                OnPropertyChanged(nameof(ServiceDown));
        }
    }

    public bool ServiceDown => !_serviceUp;

    public ObservableCollection<ProfileRowViewModel> Profiles { get; } = [];
    public ObservableCollection<RuleRowViewModel> Rules { get; } = [];
    public bool HasRules => Rules.Count > 0;
    public ObservableCollection<TempRuleRowViewModel> TemperatureRules { get; } = [];
    public bool HasTemperatureRules => TemperatureRules.Count > 0;
    public RelayCommand AddTemperatureRuleCommand { get; }
    public IReadOnlyList<ProfileOption> ProfileOptions => _profileOptions;

    // ---------- Nuevo perfil ----------

    public bool IsAdding { get => _isAdding; set => Set(ref _isAdding, value); }
    public string NewName { get => _newName; set => Set(ref _newName, value); }
    public bool NewFans { get => _newFans; set => Set(ref _newFans, value); }
    public bool NewLights { get => _newLights; set => Set(ref _newLights, value); }
    public RelayCommand StartNewCommand { get; }
    public RelayCommand SaveNewCommand { get; }
    public RelayCommand CancelNewCommand { get; }

    // ---------- Añadir juego ----------

    public bool IsPickerOpen { get => _isPickerOpen; set => Set(ref _isPickerOpen, value); }
    public ObservableCollection<RunningProgram> RunningPrograms { get; } = [];
    public bool NoRunningPrograms => RunningPrograms.Count == 0;
    public RelayCommand OpenPickerCommand { get; }
    public RelayCommand BrowseCommand { get; }

    // ---------- Ciclo ----------

    public async Task<int?> RefreshAsync()
    {
        var status = await ProfilesClient.GetStatusAsync();
        if (status is not null)
            _curves = (await FanClient.GetStatusAsync())?.Curves;
        Show(status, force: false);
        return null;
    }

    private void Show(ProfileStatus? status, bool force)
    {
        ServiceUp = status is not null;
        if (status is null)
            return;

        var inUse = status.Profiles.FirstOrDefault(p => p.Id == status.InUseId);
        InUseText = inUse?.Name ?? "Ninguno";
        RuleText = status.RuleName is { } game ? $"Lo puso la regla de {game}" : null;

        // Mientras se edita algo (nombre, borrar, nuevo, añadir juego) o justo después, no se rehace la lista.
        bool editing = IsAdding || IsPickerOpen || Profiles.Any(p => p.IsEditing) || DateTime.UtcNow - _lastEdit < EditHold;
        string key = string.Join('\n', status.Profiles.Select(p => $"{p.Id}|{p.Name}|{ProfilesClient.Summary(p, _curves)}"))
                     + "#" + status.InUseId + "#" + string.Join('\n', status.Rules.Select(r => $"{r.Id}|{r.ProfileId}|{r.Enabled}"))
                     + "#" + string.Join('\n', (status.TemperatureRules ?? []).Select(r => $"{r.Id}|{r.Source}|{r.LimitC}|{r.ProfileId}|{r.Enabled}"));
        if (key == _key || (editing && !force))
            return;
        _key = key;

        _profileOptions = status.Profiles.Select(p => new ProfileOption(p.Id, p.Name)).ToArray();
        OnPropertyChanged(nameof(ProfileOptions));

        Profiles.Clear();
        foreach (var p in status.Profiles)
            Profiles.Add(new ProfileRowViewModel(this, p, ProfilesClient.Summary(p, _curves), p.Id == status.InUseId,
                status.Rules.Count(r => r.ProfileId == p.Id)));
        Rules.Clear();
        foreach (var r in status.Rules)
            Rules.Add(new RuleRowViewModel(this, r));
        OnPropertyChanged(nameof(HasRules));
        TemperatureRules.Clear();
        foreach (var r in status.TemperatureRules ?? [])
            TemperatureRules.Add(new TempRuleRowViewModel(this, r));
        OnPropertyChanged(nameof(HasTemperatureRules));
    }

    private async Task RunAsync(Task<ProfileResult> call)
    {
        _lastEdit = DateTime.UtcNow;
        Error = null;
        var result = await call;
        if (result.Error is not null)
            Error = result.Error;
        _lastEdit = DateTime.MinValue;
        Show(result.Status, force: true);
    }

    // ---------- Acciones de perfiles ----------

    public async void Apply(ProfileRowViewModel row) => await RunAsync(ProfilesClient.ApplyAsync(row.Id));

    public async void UpdateWithNow(ProfileRowViewModel row) =>
        await RunAsync(ProfilesClient.SaveAsync(new ProfileSaveRequest(row.Id, row.Name,
            IncludeFans: row.Profile.Fans is not null, IncludeLighting: row.Profile.Lighting is not null, CaptureNow: true)));

    public async void Rename(ProfileRowViewModel row)
    {
        row.IsRenaming = false;
        if (string.IsNullOrWhiteSpace(row.RenameText) || row.RenameText.Trim() == row.Name)
            return;
        await RunAsync(ProfilesClient.SaveAsync(new ProfileSaveRequest(row.Id, row.RenameText, false, false, CaptureNow: false)));
    }

    public async void Delete(ProfileRowViewModel row)
    {
        row.IsConfirmingDelete = false;
        await RunAsync(ProfilesClient.DeleteAsync(row.Id));
    }

    private async Task SaveNewAsync()
    {
        if (!NewFans && !NewLights)
        {
            Error = "Marca al menos ventiladores o luces.";
            return;
        }
        IsAdding = false;
        await RunAsync(ProfilesClient.SaveAsync(new ProfileSaveRequest(null, NewName, NewFans, NewLights, CaptureNow: true)));
    }

    // ---------- Reglas por temperatura ----------

    public async void TemperatureRulesChanged()
    {
        _lastEdit = DateTime.UtcNow;
        await RunAsync(ProfilesClient.SetTemperatureRulesAsync(TemperatureRules.Select(r => r.ToRule()).ToArray()));
    }

    public void RemoveTemperatureRule(TempRuleRowViewModel row)
    {
        TemperatureRules.Remove(row);
        OnPropertyChanged(nameof(HasTemperatureRules));
        TemperatureRulesChanged();
    }

    private void AddTemperatureRule()
    {
        string profileId = Profiles.FirstOrDefault(p => !p.IsInUse)?.Id ?? Profiles.FirstOrDefault()?.Id ?? "";
        TemperatureRules.Add(new TempRuleRowViewModel(this, new TemperatureRule
        {
            Source = LightingSource.Max,
            LimitC = 80,
            ProfileId = profileId,
        }));
        OnPropertyChanged(nameof(HasTemperatureRules));
        TemperatureRulesChanged();
    }

    // ---------- Reglas ----------

    public async void RulesChanged()
    {
        _lastEdit = DateTime.UtcNow;
        await RunAsync(ProfilesClient.SetRulesAsync(Rules.Select(r => r.ToRule()).ToArray()));
    }

    public void RemoveRule(RuleRowViewModel row)
    {
        Rules.Remove(row);
        OnPropertyChanged(nameof(HasRules));
        RulesChanged();
    }

    private void AddRule(string exe)
    {
        IsPickerOpen = false;
        string normalized = GameRule.NormalizeExe(exe);
        if (normalized.Length == 0)
            return;
        if (Rules.Any(r => r.Exe == normalized))
        {
            Error = "Ese juego ya tiene una regla.";
            return;
        }
        string profileId = Profiles.FirstOrDefault(p => p.IsInUse)?.Id ?? Profiles.FirstOrDefault()?.Id ?? "";
        Rules.Add(new RuleRowViewModel(this, new GameRule
        {
            Exe = normalized,
            Name = ProfileData.DefaultName(normalized),
            ProfileId = profileId,
        }));
        OnPropertyChanged(nameof(HasRules));
        RulesChanged();
    }

    /// <summary>Programas abiertos con ventana (sin Aethervents), para elegir el juego.</summary>
    private void LoadRunningPrograms()
    {
        RunningPrograms.Clear();
        var found = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero || process.ProcessName.StartsWith("Aethervents", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string title = string.IsNullOrWhiteSpace(process.MainWindowTitle) ? process.ProcessName : process.MainWindowTitle;
                    found.TryAdd(process.ProcessName, title);
                }
                catch (InvalidOperationException)
                {
                    // Se cerró mientras se leía.
                }
            }
        }
        foreach (var (name, title) in found)
        {
            string exe = GameRule.NormalizeExe(name);
            RunningPrograms.Add(new RunningProgram(title, exe, new RelayCommand(_ => AddRule(exe))));
        }
        OnPropertyChanged(nameof(NoRunningPrograms));
    }

    private void Browse()
    {
        IsPickerOpen = false;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Elige el ejecutable del juego",
            Filter = "Programas (*.exe)|*.exe",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() == true)
            AddRule(System.IO.Path.GetFileName(dialog.FileName));
    }
}
