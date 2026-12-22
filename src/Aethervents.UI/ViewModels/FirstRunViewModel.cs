using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Setup;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Un ventilador en el paso 1 de la guía: nombre, RPM y botón «Identificar».</summary>
public sealed class FirstRunFanRow : ObservableObject
{
    private string _name;
    private float? _rpm;
    private int? _identifyLeft;

    public FirstRunFanRow(FirstRunFan fan, string savedName)
    {
        Fan = fan;
        _name = savedName;
        _rpm = fan.Rpm;
        IdentifyCommand = new RelayCommand(async _ => await IdentifyAsync(), _ => Fan.CanIdentify && _identifyLeft is null);
        SuggestCommand = new RelayCommand(p => Name = p as string ?? "");
    }

    public FirstRunFan Fan { get; }

    public string Title => Fan.MemberNames.Length == 0
        ? Fan.HardwareName
        : $"{Fan.HardwareName} y {string.Join(", ", Fan.MemberNames)}";

    public string Subtitle => $"{(Fan.IsGpu ? "Tarjeta gráfica" : "Placa base")} · {RpmText}";

    public string RpmText => _rpm is { } r ? $"{r:0} RPM" : "sin lectura";

    public bool IsPump => Fan.IsPump;
    public bool CanIdentify => Fan.CanIdentify;
    public IReadOnlyList<string> Suggestions => FirstRunGuide.NameSuggestions;

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public bool IsIdentifying => _identifyLeft is not null;
    public bool ShowIdentifyButton => CanIdentify && !IsIdentifying;
    public string IdentifyText => _identifyLeft is { } s ? $"Al 100 % · quedan {s} s" : "";
    public double IdentifyProgress => _identifyLeft is { } s ? 1.0 - s / (double)FanLimits.IdentifySeconds : 0;

    public RelayCommand IdentifyCommand { get; }
    public RelayCommand SuggestCommand { get; }

    /// <summary>El servicio dice cuánto queda de «Identificar» y a cuántas RPM gira ahora.</summary>
    public void Update(FanChannelInfo? channel)
    {
        if (channel is null)
            return;
        _rpm = channel.Rpm;
        _identifyLeft = channel.IdentifySecondsLeft is > 0 ? channel.IdentifySecondsLeft : null;
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(IsIdentifying));
        OnPropertyChanged(nameof(ShowIdentifyButton));
        OnPropertyChanged(nameof(IdentifyText));
        OnPropertyChanged(nameof(IdentifyProgress));
    }

    private async Task IdentifyAsync()
    {
        _identifyLeft = FanLimits.IdentifySeconds;
        Notify();
        var result = await FanClient.IdentifyAsync(Fan.ControlId);
        if (result.Status is { } status)
            Update(status.Channels.FirstOrDefault(c => c.ControlId == Fan.ControlId));
        else
        {
            _identifyLeft = null;
            Notify();
        }
    }
}

/// <summary>
/// Guía de primeros pasos: ventiladores (identificar y poner nombre), modo general y luces. Sale la primera vez
/// que se abre la ventana y se puede repetir desde Ajustes. «Saltar» no cambia nada.
/// </summary>
public sealed class FirstRunViewModel : ObservableObject
{
    public const int StepWelcome = 0, StepFans = 1, StepMode = 2, StepLights = 3, StepDone = 4;

    private readonly Action _close;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _step;
    private string? _curveId = "balanced";
    private FirstRunLights _lights = FirstRunLights.Temperature;
    private LightingSource _source = LightingSource.Max;
    private string _color = "#8B5CF6";
    private bool _startWithWindows = true;
    private string _welcomeStatus = "Buscando tu hardware…";
    private string? _error;
    private bool _busy;
    private bool _triedOnce;
    private FanStatus? _fans;
    private LightingStatus? _lighting;

    public FirstRunViewModel(Action close)
    {
        _close = close;
        _startWithWindows = App.UiSettings.StartWithWindows || !App.UiSettings.FirstRunDone;
        NextCommand = new RelayCommand(_ => Step = Math.Min(StepDone, NextStep(_step)));
        BackCommand = new RelayCommand(_ => Step = Math.Max(StepWelcome, _step - 1), _ => _step > StepWelcome);
        SkipCommand = new RelayCommand(_ => Skip());
        FinishCommand = new RelayCommand(async _ => await FinishAsync(), _ => !_busy);
        PickColorCommand = new RelayCommand(p => { if (p is string c) Color = c; });
        RescanLightsCommand = new RelayCommand(async _ => await RescanLightsAsync());
        _poll.Tick += async (_, _) => await RefreshFansAsync();
        _ = LoadAsync();
    }

    // Pasos ---------------------------------------------------------------

    public int Step
    {
        get => _step;
        set
        {
            if (!Set(ref _step, value))
                return;
            foreach (var name in new[] { nameof(IsWelcome), nameof(IsFans), nameof(IsMode), nameof(IsLights), nameof(IsDone),
                         nameof(ShowStepper), nameof(Step1State), nameof(Step2State), nameof(Step3State),
                         nameof(SummaryFans), nameof(SummaryMode), nameof(SummaryLights) })
                OnPropertyChanged(name);
            if (value == StepFans)
                _poll.Start();
            else
                _poll.Stop();
        }
    }

    public bool IsWelcome => _step == StepWelcome;
    public bool IsFans => _step == StepFans;
    public bool IsMode => _step == StepMode;
    public bool IsLights => _step == StepLights;
    public bool IsDone => _step == StepDone;
    public bool ShowStepper => _step is >= StepFans and <= StepLights;

    /// <summary>«done», «current» o «next», para pintar el indicador de pasos.</summary>
    public string Step1State => StateOf(StepFans);
    public string Step2State => StateOf(StepMode);
    public string Step3State => StateOf(StepLights);

    private string StateOf(int step) => _step > step ? "done" : _step == step ? "current" : "next";

    /// <summary>Sin servicio de ventiladores, el paso 1 y el 2 no tienen nada que hacer.</summary>
    private int NextStep(int step)
    {
        int next = step + 1;
        if (next is StepFans or StepMode && !HasFans)
            next = StepLights;
        return next;
    }

    public string WelcomeStatus
    {
        get => _welcomeStatus;
        private set => Set(ref _welcomeStatus, value);
    }

    // Ventiladores ----------------------------------------------------------

    public ObservableCollection<FirstRunFanRow> Fans { get; } = [];
    public bool HasFans => Fans.Count > 0;
    public string EmptySlotsText { get; private set; } = "";
    public bool HasEmptySlots => EmptySlotsText.Length > 0;

    // Modo ------------------------------------------------------------------

    public bool ModeSilent { get => _curveId == "silent"; set { if (value) SetCurve("silent"); } }
    public bool ModeBalanced { get => _curveId == "balanced"; set { if (value) SetCurve("balanced"); } }
    public bool ModePerformance { get => _curveId == "performance"; set { if (value) SetCurve("performance"); } }
    public bool ModeBios { get => _curveId is null; set { if (value) SetCurve(null); } }

    private void SetCurve(string? id)
    {
        _curveId = id;
        foreach (var n in new[] { nameof(ModeSilent), nameof(ModeBalanced), nameof(ModePerformance), nameof(ModeBios) })
            OnPropertyChanged(n);
    }

    // Luces -----------------------------------------------------------------

    public IReadOnlyList<LightingDeviceInfo> LightDevices => _lighting?.Devices ?? [];
    public bool LightsFound => LightDevices.Count > 0;
    public bool NoLights => !LightsFound;

    public bool LightsTemperature { get => _lights == FirstRunLights.Temperature; set { if (value) SetLights(FirstRunLights.Temperature); } }
    public bool LightsStatic { get => _lights == FirstRunLights.Static; set { if (value) SetLights(FirstRunLights.Static); } }
    public bool LightsBreathing { get => _lights == FirstRunLights.Breathing; set { if (value) SetLights(FirstRunLights.Breathing); } }
    public bool LightsRainbow { get => _lights == FirstRunLights.Rainbow; set { if (value) SetLights(FirstRunLights.Rainbow); } }
    public bool LightsOff { get => _lights == FirstRunLights.Off; set { if (value) SetLights(FirstRunLights.Off); } }
    public bool LightsKeep { get => _lights == FirstRunLights.Keep; set { if (value) SetLights(FirstRunLights.Keep); } }
    public bool ShowSource => _lights == FirstRunLights.Temperature;
    public bool ShowColor => _lights is FirstRunLights.Static or FirstRunLights.Breathing;

    private void SetLights(FirstRunLights choice)
    {
        _lights = choice;
        foreach (var n in new[] { nameof(LightsTemperature), nameof(LightsStatic), nameof(LightsBreathing), nameof(LightsRainbow),
                     nameof(LightsOff), nameof(LightsKeep), nameof(ShowSource), nameof(ShowColor) })
            OnPropertyChanged(n);
    }

    public bool SourceMax { get => _source == LightingSource.Max; set { if (value) SetSource(LightingSource.Max); } }
    public bool SourceCpu { get => _source == LightingSource.Cpu; set { if (value) SetSource(LightingSource.Cpu); } }
    public bool SourceGpu { get => _source == LightingSource.Gpu; set { if (value) SetSource(LightingSource.Gpu); } }

    private void SetSource(LightingSource source)
    {
        _source = source;
        OnPropertyChanged(nameof(SourceMax));
        OnPropertyChanged(nameof(SourceCpu));
        OnPropertyChanged(nameof(SourceGpu));
    }

    public IReadOnlyList<string> Colors { get; } = ["#8B5CF6", "#2B8CF0", "#22C55E", "#FACC15", "#F97316", "#EF4444", "#EC4899", "#FFFFFF"];

    public string Color
    {
        get => _color;
        set => Set(ref _color, value);
    }

    // Final -----------------------------------------------------------------

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set => Set(ref _startWithWindows, value);
    }

    public string SummaryFans
    {
        get
        {
            if (!HasFans)
                return "No se encontraron ventiladores";
            var names = Fans.Select(f => f.IsPump ? $"{Shown(f)} (protegida)" : Shown(f)).ToList();
            return string.Join(" · ", names);
        }
    }

    private static string Shown(FirstRunFanRow f) => string.IsNullOrWhiteSpace(f.Name) ? f.Fan.HardwareName : f.Name.Trim();

    public string SummaryMode => !HasFans ? "Sin cambios" : _curveId switch
    {
        "silent" => "Silencioso, en todos los ventiladores",
        "balanced" => "Equilibrado, en todos los ventiladores",
        "performance" => "Rendimiento, en todos los ventiladores",
        _ => "Los controla la BIOS",
    };

    public string SummaryLights => !LightsFound ? "No hay luces compatibles" : _lights switch
    {
        FirstRunLights.Temperature => "Temperatura, siguiendo " + (_source switch
        {
            LightingSource.Cpu => "el procesador",
            LightingSource.Gpu => "la tarjeta gráfica",
            _ => "la más alta",
        }),
        FirstRunLights.Static => "Color fijo " + _color,
        FirstRunLights.Breathing => "Respiración " + _color,
        FirstRunLights.Rainbow => "Arcoíris",
        FirstRunLights.Off => "Apagadas",
        _ => "Sin cambios",
    };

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

    public RelayCommand NextCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand SkipCommand { get; }
    public RelayCommand FinishCommand { get; }
    public RelayCommand PickColorCommand { get; }
    public RelayCommand RescanLightsCommand { get; }

    // Datos del servicio ------------------------------------------------------

    private async Task LoadAsync()
    {
        _fans = await FanClient.GetStatusAsync();
        try
        {
            _lighting = await LightingClient.GetStatusAsync();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            _lighting = null;
        }

        if (_fans is { Available: true } fans)
        {
            var prefs = SensorPreferencesService.Instance.Current;
            foreach (var fan in FirstRunGuide.Fans(fans))
                Fans.Add(new FirstRunFanRow(fan, prefs.Names.TryGetValue(fan.NameKey, out var n) ? n : ""));
            var empty = FirstRunGuide.EmptySlots(fans);
            EmptySlotsText = empty.Count == 0 ? "" : $"{JoinNames(empty)} no {(empty.Count == 1 ? "tiene" : "tienen")} nada conectado: "
                + "se ocultan solos. Si conectas algo, aparecerá cuando empiece a girar.";
        }

        int pumps = Fans.Count(f => f.IsPump);
        int fanCount = Fans.Where(f => !f.IsPump).Sum(f => 1 + f.Fan.MemberNames.Length);
        int lights = LightDevices.Count;
        WelcomeStatus = _fans is null
            ? "El servicio de Aethervents no responde: los pasos de ventiladores y luces se saltarán."
            : $"Servicio conectado · {Count(fanCount, "ventilador", "ventiladores")}"
              + (pumps > 0 ? $", {Count(pumps, "bomba", "bombas")}" : "")
              + $" y {Count(lights, "dispositivo de luz", "dispositivos de luz")} encontrados";

        foreach (var n in new[] { nameof(HasFans), nameof(EmptySlotsText), nameof(HasEmptySlots), nameof(LightDevices),
                     nameof(LightsFound), nameof(NoLights), nameof(SummaryFans), nameof(SummaryMode), nameof(SummaryLights) })
            OnPropertyChanged(n);
    }

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    private static string JoinNames(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " y " + names[^1];

    private async Task RefreshFansAsync()
    {
        var status = await FanClient.GetStatusAsync();
        if (status is null)
            return;
        foreach (var row in Fans)
            row.Update(status.Channels.FirstOrDefault(c => c.ControlId == row.Fan.ControlId));
    }

    private async Task RescanLightsAsync()
    {
        var result = await LightingClient.RescanAsync();
        if (result.Status is { } status)
            _lighting = status;
        OnPropertyChanged(nameof(LightDevices));
        OnPropertyChanged(nameof(LightsFound));
        OnPropertyChanged(nameof(NoLights));
    }

    // Saltar y terminar --------------------------------------------------------

    private void Skip()
    {
        MarkDone();
        Close();
    }

    private async Task FinishAsync()
    {
        if (_triedOnce && Error is not null)
        {
            Close();
            return;
        }

        _busy = true;
        var errors = new List<string>();
        try
        {
            // Nombres: los mismos que se ponen con el lápiz en Ventiladores.
            var prefs = SensorPreferencesService.Instance.Current;
            foreach (var row in Fans)
                prefs.SetName(row.Fan.NameKey, row.Name);
            SensorPreferencesService.Instance.Save();

            // Modo general y todos los ventiladores (menos la bomba) siguiéndolo. Con la BIOS, «seguirlo» es dejarlo a la BIOS.
            if (_fans is { Available: true } fans)
            {
                var active = await FanClient.SetActiveCurveAsync(_curveId);
                if (active.Error is { } e1)
                    errors.Add(e1);
                else
                    foreach (var id in FirstRunGuide.ChannelsToFollowGeneral(fans))
                        if ((await FanClient.SetAsync(id, FanMode.Auto)).Error is { } e2)
                        {
                            errors.Add(e2);
                            break;
                        }
            }

            // Luces: todas en el modo elegido.
            if (_lighting is { } lighting && LightsFound)
            {
                var settings = lighting.Settings.Clone();
                if (FirstRunGuide.ApplyLights(settings, _lights, _color, _source)
                    && (await LightingClient.SetAsync(settings)).Error is { } e3)
                    errors.Add(e3);
            }

            App.UiSettings.StartWithWindows = _startWithWindows;
            try
            {
                StartupRegistration.Set(_startWithWindows);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                errors.Add("No se pudo cambiar el inicio con Windows.");
            }
            MarkDone();
        }
        finally
        {
            _busy = false;
        }

        if (errors.Count == 0)
        {
            Close();
            return;
        }
        _triedOnce = true;
        Error = "Algunas cosas no se pudieron aplicar: " + string.Join(" ", errors.Distinct())
                + " Puedes cambiarlas en Ventiladores o Iluminación. Pulsa «Ir al Inicio» para cerrar.";
    }

    private static void MarkDone()
    {
        App.UiSettings.FirstRunDone = true;
        try
        {
            App.UiStore.Save(App.UiSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Si no se puede guardar, la guía volverá a salir la próxima vez: no pasa nada más.
        }
    }

    /// <summary>Deja de preguntar al servicio (también si se cierra la ventana con la guía abierta).</summary>
    public void Stop() => _poll.Stop();

    private void Close()
    {
        Stop();
        _close();
    }
}
