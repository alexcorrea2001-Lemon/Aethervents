using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Alerts;
using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Cifra grande del Inicio: temperatura o uso de la CPU o la GPU, con su línea de 5 minutos.</summary>
public sealed class StatTileViewModel(string id, string label) : ObservableObject
{
    private string _value = "—";
    private string _unit = "";
    private string _sub = "";
    private Brush? _brush;
    private IReadOnlyList<float?>? _values;
    private bool _showLine = true;

    /// <summary>«cpu» o «gpu»: la tarjeta del diseño a la que pertenece.</summary>
    public string Id { get; } = id;
    public string Label { get; } = label;

    /// <summary>Icono de la esquina de la tarjeta.</summary>
    public string Icon => Label switch
    {
        "Procesador" => "\uE950",
        "Uso del procesador" => "\uEC4A",
        _ => "\uE9D9",
    };

    /// <summary>Las dos tarjetas de la gráfica llevan el dibujo de una tarjeta gráfica (la fuente de iconos no tiene).</summary>
    public bool IsGpu => Label is "Tarjeta gráfica" or "Uso de la gráfica";

    private Brush? _level;

    /// <summary>Punto junto a la temperatura: verde normal, amarillo alta, rojo muy alta. Null en las de uso.</summary>
    public Brush? Level { get => _level; set => Set(ref _level, value); }
    public string Value { get => _value; set => Set(ref _value, value); }
    public string Unit { get => _unit; set => Set(ref _unit, value); }
    public string Sub { get => _sub; set => Set(ref _sub, value); }
    public Brush? Brush { get => _brush; set => Set(ref _brush, value); }
    public IReadOnlyList<float?>? Values { get => _values; set => Set(ref _values, value); }
    public bool ShowLine { get => _showLine; set => Set(ref _showLine, value); }
    public string? SensorId { get; set; }

    public void Set(SensorReading? reading, string sub)
    {
        SensorId = reading?.Id;
        string text = SensorFormat.Value(reading);
        int space = text.LastIndexOf(' ');
        (Value, Unit) = reading?.Value is null || space < 0 ? ("—", "") : (text[..space], text[(space + 1)..]);
        Sub = sub;
        if (SensorId is null)
            Values = null;
    }
}

/// <summary>Tarjeta de la columna de la derecha (memoria o discos). La plantilla se elige por su Id.</summary>
public sealed record DashboardTile(string Id, DashboardViewModel Owner);

/// <summary>Fila de la tarjeta de ventiladores: nombre, barra de velocidad y RPM.</summary>
public sealed record FanRowItem(string Name, double Percent, Brush BarBrush, string Rpm, bool HasBar)
{
    /// <summary>Porcentaje que recibe, junto a la barra; vacío si no se sabe.</summary>
    public string PercentText => HasBar ? $"{Percent:0} %" : "";

    /// <summary>Parte llena y vacía de la barra (columnas proporcionales), con el tirador al final de la llena.</summary>
    public System.Windows.GridLength Filled => new(HasBar ? Math.Clamp(Percent, 0.001, 100) : 0.001, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength Rest => new(Math.Max(0.001, 100 - (HasBar ? Math.Clamp(Percent, 0, 100) : 0)), System.Windows.GridUnitType.Star);
}

/// <summary>Un disco: nombre, espacio ocupado y temperatura.</summary>
public sealed record DriveItem(string Name, string UsedText, double UsedPercent, bool HasUsed, string Temperature, Brush TemperatureBrush);

/// <summary>Modo de luz en la tarjeta de Iluminación del Inicio.</summary>
public sealed record LightingModeItem(ChoiceOption<LightingMode> Option, string Sub)
{
    public string Icon => Option.Value switch
    {
        LightingMode.Off => "\uE7E8",
        LightingMode.Static => "\uE790",
        LightingMode.Breathing => "\uE9D9",
        LightingMode.Rainbow => "\uE706",
        _ => "\uE9CA",
    };
}

/// <summary>
/// Un dispositivo en la tarjeta de Iluminación del Inicio: su color actual y su modo. Se conserva entre refrescos
/// (solo cambian color y texto) para que un clic no se pierda al regenerarse el botón.
/// </summary>
public sealed class LightingDeviceLine(string key, string name, RelayCommand open) : ObservableObject
{
    private Brush _color = Brushes.Transparent;
    private string _modeText = "";

    public string Key { get; } = key;
    public string Name { get; } = name;
    public RelayCommand Open { get; } = open;
    public Brush Color { get => _color; set => Set(ref _color, value); }
    public string ModeText { get => _modeText; set => Set(ref _modeText, value); }
}

/// <summary>Fila del panel «Personalizar»: una tarjeta, si se ve y botones para moverla.</summary>
public sealed class DashboardCardOption : ObservableObject
{
    private readonly DashboardViewModel _owner;

    public DashboardCardOption(DashboardViewModel owner, string id)
    {
        _owner = owner;
        Id = id;
        UpCommand = new RelayCommand(_ => _owner.MoveCard(Id, -1));
        DownCommand = new RelayCommand(_ => _owner.MoveCard(Id, +1));
    }

    public string Id { get; }
    public string Title => DashboardLayout.Title(Id);
    public string RowText => DashboardLayout.IsLarge(Id) ? "Fila de arriba" : "Fila de abajo";
    public RelayCommand UpCommand { get; }
    public RelayCommand DownCommand { get; }

    public bool IsVisible
    {
        get => _owner.Layout.IsVisible(Id);
        set
        {
            _owner.Layout.SetVisible(Id, value);
            OnPropertyChanged();
            _owner.LayoutChanged();
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsVisible));
}

/// <summary>
/// Inicio: cifras grandes de CPU y GPU con su línea, el modo de los ventiladores, los ventiladores,
/// la memoria y los discos. Pide los datos al servicio solo mientras la vista está en pantalla.
/// </summary>
public sealed class DashboardViewModel : ObservableObject
{
    private const int ChartSeconds = 300;
    private const int MemoryBlocks = 32;
    private static readonly TimeSpan ActiveEditHold = TimeSpan.FromSeconds(3);
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private readonly StatTileViewModel _cpuTemp = new(DashboardLayout.Cpu, "Procesador");
    private readonly StatTileViewModel _gpuTemp = new(DashboardLayout.Gpu, "Tarjeta gráfica");
    private readonly StatTileViewModel _cpuLoad = new(DashboardLayout.Cpu, "Uso del procesador");
    private readonly StatTileViewModel _gpuLoad = new(DashboardLayout.Gpu, "Uso de la gráfica");

    private string? _notice;
    private string _updatedText = "";
    private bool _isCustomizing;
    private string _curvesKey = "";
    private string? _activeKey;
    private bool _updatingActive;
    private DateTime _lastActiveEdit = DateTime.MinValue;
    private IReadOnlyList<CurveChoice> _fanModes = [];
    private string _fanModeHint = "";
    private FanStatus? _fanStatus;
    private IReadOnlyList<FanRowItem> _fans = [];
    private string? _fanHint;
    private string _memoryUsed = "—";
    private string _memoryTotal = "";
    private string _memoryFree = "";
    private IReadOnlyList<bool> _memoryBlocks = [];
    private IReadOnlyList<DriveItem> _drives = [];
    private LightingStatus? _lighting;
    private LightingSettings? _lightingSettings;
    private DateTime _lastLightingEdit = DateTime.MinValue;
    private bool _updatingLighting;
    private string? _lightingNote;

    public DashboardViewModel()
    {
        Layout = App.UiSettings.Dashboard;
        Layout.Normalize();
        CardOptions = Layout.Cards.Select(c => new DashboardCardOption(this, c.Id)).ToList();
        CustomizeCommand = new RelayCommand(_ => IsCustomizing = !IsCustomizing);
        ResetLayoutCommand = new RelayCommand(_ =>
        {
            Layout.Reset();
            ReorderOptions();
            OnPropertyChanged(nameof(ShowCharts));
            OnPropertyChanged(nameof(ShowFanQuickControl));
            LayoutChanged();
        });
        LightingModes = LightingEffects.GeneralModes
            .Select(m => new LightingModeItem(new ChoiceOption<LightingMode>(LightingEffects.ModeName(m), m, OnLightingModeChosen), m switch
            {
                LightingMode.Off => "Apagadas",
                LightingMode.Static => "Color fijo",
                LightingMode.Breathing => "Sube y baja",
                LightingMode.Rainbow => "Todos los colores",
                _ => "Según el calor",
            }))
            .ToArray();
        OpenLightingCommand = new RelayCommand(_ => MainViewModel.Current?.OpenLighting(null));
        OpenFansCommand = new RelayCommand(_ => MainViewModel.Current?.OpenSection("Ventiladores"));
        OpenOpenRgbCommand = new RelayCommand(_ =>
        {
            if (OpenRgbLauncher.FindPath() is { } path)
                OpenRgbLauncher.Launch(path, visible: true);
        });
        ApplyLayout();
    }

    /// <summary>Aviso destacado: servicio parado, sin PawnIO, esperando datos...</summary>
    public string? Notice
    {
        get => _notice;
        private set
        {
            if (Set(ref _notice, value))
                OnPropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);
    public string UpdatedText { get => _updatedText; private set => Set(ref _updatedText, value); }

    // ---------- Personalizar ----------

    public DashboardLayout Layout { get; }
    public RelayCommand CustomizeCommand { get; }
    public RelayCommand ResetLayoutCommand { get; }
    public bool IsCustomizing { get => _isCustomizing; set => Set(ref _isCustomizing, value); }

    /// <summary>Filas del panel «Personalizar», en el orden actual.</summary>
    public ObservableCollection<DashboardCardOption> CardOptionsView { get; } = [];

    private List<DashboardCardOption> CardOptions { get; }

    /// <summary>Cifras grandes visibles: primero las temperaturas y luego los usos, en el orden elegido.</summary>
    public ObservableCollection<StatTileViewModel> Tiles { get; } = [];

    private bool _compact;

    /// <summary>Ventana estrecha: las cifras grandes van de dos en dos y la fila de abajo se apila.</summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            if (!Set(ref _compact, value))
                return;
            foreach (var name in new[] { nameof(TileColumns), nameof(ModesColumn), nameof(FansColumn), nameof(SideColumn) })
                OnPropertyChanged(name);
        }
    }

    public int TileColumns => Compact ? Math.Min(2, Math.Max(1, Tiles.Count)) : Math.Max(1, Tiles.Count);
    public bool HasTiles => Tiles.Count > 0;

    public bool ShowFanCards => Layout.IsVisible(DashboardLayout.Fans);
    public bool ShowModesCard => ShowFanCards && Layout.ShowFanQuickControl;
    public bool ShowMemory => Layout.IsVisible(DashboardLayout.Memory);
    public bool ShowStorage => Layout.IsVisible(DashboardLayout.Storage);
    public bool ShowLighting => Layout.IsVisible(DashboardLayout.Lighting);
    public bool ShowSide => ShowMemory || ShowStorage || ShowLighting;

    /// <summary>Memoria y discos, en el orden elegido.</summary>
    public ObservableCollection<DashboardTile> SideCards { get; } = [];

    // Anchos de la fila de abajo: el modo (fijo), los ventiladores y la columna de memoria y discos.
    // En estrecho, el modo y los ventiladores se reparten el ancho y la columna de memoria y discos pasa debajo.
    public GridLength ModesColumn => !ShowModesCard ? new GridLength(0)
        : Compact ? new GridLength(1, GridUnitType.Star) : new GridLength(340);
    public GridLength FansColumn => !ShowFanCards ? new GridLength(0)
        : Compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0.9, GridUnitType.Star);
    public GridLength SideColumn => ShowSide && !Compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    public bool HasBottom => ShowFanCards || ShowSide;
    public bool NothingVisible => !HasTiles && !HasBottom;

    public bool ShowCharts
    {
        get => Layout.ShowCharts;
        set
        {
            Layout.ShowCharts = value;
            OnPropertyChanged();
            LayoutChanged();
        }
    }

    public bool ShowFanQuickControl
    {
        get => Layout.ShowFanQuickControl;
        set
        {
            Layout.ShowFanQuickControl = value;
            OnPropertyChanged();
            LayoutChanged();
        }
    }

    public void MoveCard(string id, int delta)
    {
        if (!Layout.Move(id, delta))
            return;
        ReorderOptions();
        LayoutChanged();
    }

    /// <summary>Aplica el diseño y lo guarda en ui.json.</summary>
    public void LayoutChanged()
    {
        ApplyLayout();
        try
        {
            App.UiStore.Save(App.UiSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "No se pudo guardar el diseño del Inicio: " + ex.Message;
        }
    }

    private void ReorderOptions()
    {
        CardOptions.Sort((a, b) => Layout.Cards.FindIndex(c => c.Id == a.Id).CompareTo(Layout.Cards.FindIndex(c => c.Id == b.Id)));
        foreach (var option in CardOptions)
            option.Refresh();
    }

    private void ApplyLayout()
    {
        if (!CardOptionsView.SequenceEqual(CardOptions))
        {
            CardOptionsView.Clear();
            foreach (var option in CardOptions)
                CardOptionsView.Add(option);
        }

        var large = Layout.VisibleIn(large: true);
        var temps = large.Select(id => id == DashboardLayout.Cpu ? _cpuTemp : _gpuTemp);
        var loads = large.Select(id => id == DashboardLayout.Cpu ? _cpuLoad : _gpuLoad);
        SideCards.Clear();
        foreach (var id in Layout.VisibleIn(large: false).Where(id => id != DashboardLayout.Fans))
            SideCards.Add(new DashboardTile(id, this));

        Tiles.Clear();
        foreach (var tile in temps.Concat(loads))
        {
            tile.ShowLine = Layout.ShowCharts;
            Tiles.Add(tile);
        }

        foreach (var name in new[]
                 {
                     nameof(TileColumns), nameof(HasTiles), nameof(ShowFanCards), nameof(ShowModesCard), nameof(ShowMemory),
                     nameof(ShowStorage), nameof(ShowLighting), nameof(ShowSide), nameof(ModesColumn),
                     nameof(FansColumn), nameof(SideColumn), nameof(HasBottom), nameof(NothingVisible), nameof(HasFanModes),
                 })
            OnPropertyChanged(name);
    }

    // ---------- Cambio rápido de los ventiladores ----------

    /// <summary>BIOS y todas las curvas: cambian el modo general (lo que siguen los ventiladores en «Modo general»).</summary>
    public IReadOnlyList<CurveChoice> FanModes { get => _fanModes; private set => Set(ref _fanModes, value); }

    public string FanModeHint { get => _fanModeHint; private set => Set(ref _fanModeHint, value); }

    public bool HasFanModes => FanModes.Count > 0 && ShowFanQuickControl;

    private void UpdateFanModes()
    {
        if (_fanStatus is not { Available: true } status)
        {
            if (FanModes.Count > 0)
            {
                FanModes = [];
                _curvesKey = "";
                OnPropertyChanged(nameof(HasFanModes));
            }
            return;
        }

        var curves = status.Curves ?? [];
        string key = string.Join('|', curves.Select(c => c.Id + ":" + c.Name));
        if (key != _curvesKey)
        {
            _curvesKey = key;
            _updatingActive = true;
            FanModes = curves
                .Select(c => new CurveChoice(c.Name, c.Id, FanCurves.ShortLabel(c.Id, c.Source), c.Points, OnFanModeChosen))
                .Prepend(new CurveChoice("BIOS", null, FanCurves.ShortLabel(null), null, OnFanModeChosen))
                .ToArray();
            _activeKey = "\0"; // fuerza a marcar la elegida
            _updatingActive = false;
        }

        // Lo que diga el servicio, salvo justo después de un clic.
        if (DateTime.UtcNow - _lastActiveEdit >= ActiveEditHold && status.ActiveCurveId != _activeKey)
        {
            _activeKey = status.ActiveCurveId;
            _updatingActive = true;
            foreach (var option in FanModes)
                option.IsChecked = option.Value == status.ActiveCurveId;
            _updatingActive = false;
        }

        int followers = FanSlots.Followers(status.Channels);
        FanModeHint = followers switch
        {
            0 => "Ningún ventilador sigue el modo general: elígelo en Ventiladores.",
            1 => "Cambia el modo general: lo sigue 1 ventilador.",
            _ => $"Cambia el modo general: lo siguen {followers} ventiladores.",
        };
        OnPropertyChanged(nameof(HasFanModes));
    }

    private void OnFanModeChosen(CurveChoice chosen)
    {
        foreach (var option in FanModes)
            if (option != chosen)
                option.IsChecked = false;
        if (_updatingActive)
            return;
        _lastActiveEdit = DateTime.UtcNow;
        _activeKey = chosen.Value;
        _ = SetActiveAsync(chosen.Value);
    }

    private async Task SetActiveAsync(string? id)
    {
        var result = await FanClient.SetActiveCurveAsync(id);
        _lastActiveEdit = DateTime.UtcNow;
        if (result.Status is not null)
        {
            _fanStatus = result.Status;
            UpdateFanModes();
        }
    }

    // ---------- Iluminación ----------

    /// <summary>Si Aethervents controla las luces. Cambiarlo aquí se guarda al momento.</summary>
    public bool LightingEnabled
    {
        get => _lightingSettings?.Enabled ?? false;
        set
        {
            if (_lightingSettings is null || _lightingSettings.Enabled == value)
                return;
            _lightingSettings.Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LightingActive));
            _ = SaveLightingAsync();
        }
    }

    /// <summary>Hay servicio y estado de luces (si no, la tarjeta solo muestra la nota).</summary>
    public bool LightingAvailable => _lightingSettings is not null;

    /// <summary>Activa y conectada: se ven los modos y los dispositivos.</summary>
    public bool LightingActive => LightingEnabled && _lighting?.Connected == true;

    /// <summary>Los modos comunes: cambian el modo de todos los dispositivos (cada uno conserva su color, brillo y tramos).</summary>
    public IReadOnlyList<LightingModeItem> LightingModes { get; }

    public ObservableCollection<LightingDeviceLine> LightingDevices { get; } = [];

    /// <summary>«2 con ajuste propio», o por qué no hay conexión.</summary>
    public string? LightingNote
    {
        get => _lightingNote;
        private set
        {
            if (Set(ref _lightingNote, value))
                OnPropertyChanged(nameof(HasLightingNote));
        }
    }

    public bool HasLightingNote => !string.IsNullOrEmpty(LightingNote);

    /// <summary>Activa, sin conexión y con la ruta de OpenRGB puesta: se ofrece abrirlo.</summary>
    public bool CanOpenOpenRgb => LightingEnabled && _lighting?.Connected != true
        && OpenRgbLauncher.FindPath() is not null;

    public RelayCommand OpenLightingCommand { get; }
    public RelayCommand OpenFansCommand { get; }
    public RelayCommand OpenOpenRgbCommand { get; }

    private void ApplyLighting(LightingStatus? status)
    {
        _lighting = status;
        // Lo que diga el servicio, salvo justo después de un clic.
        if (status is not null && DateTime.UtcNow - _lastLightingEdit >= ActiveEditHold)
        {
            _lightingSettings = status.Settings.Clone();
            // Ya no hay interruptor general: si estaban desactivadas, se activan.
            if (!_lightingSettings.Enabled)
            {
                _lightingSettings.Enabled = true;
                _lastLightingEdit = DateTime.UtcNow;
                _ = SaveLightingAsync();
            }
            _updatingLighting = true;
            foreach (var item in LightingModes)
                item.Option.IsChecked = item.Option.Value == _lightingSettings.Mode;
            _updatingLighting = false;
        }
        else if (status is null)
        {
            _lightingSettings = null;
        }

        var shown = status is { Connected: true } ? status.Devices.Where(d => d.Enabled).ToArray() : [];
        if (!shown.Select(d => d.Key).SequenceEqual(LightingDevices.Select(l => l.Key)))
        {
            LightingDevices.Clear();
            foreach (var d in shown)
            {
                string key = d.Key;
                LightingDevices.Add(new LightingDeviceLine(key, d.Name, new RelayCommand(_ => MainViewModel.Current?.OpenLighting(key))));
            }
        }
        for (int i = 0; i < shown.Length; i++)
        {
            var d = shown[i];
            var line = LightingDevices[i];
            line.Color = d.CurrentColor is { } hex ? LightingEffectEditor.ToBrush(hex) : Brushes.Transparent;
            line.ModeText = LightingEffects.ModeName(d.Mode);
        }

        LightingNote = status is null ? "El servicio de Aethervents no está en marcha."
            : !status.Settings.Enabled ? "Aethervents no está controlando las luces."
            : !status.Connected ? status.Note ?? "Sin conexión con OpenRGB."
            : null;

        foreach (var name in new[] { nameof(LightingEnabled), nameof(LightingAvailable), nameof(LightingActive), nameof(CanOpenOpenRgb) })
            OnPropertyChanged(name);
    }

    private void OnLightingModeChosen(ChoiceOption<LightingMode> chosen)
    {
        foreach (var item in LightingModes)
            if (item.Option != chosen)
                item.Option.IsChecked = false;
        if (_updatingLighting || _lightingSettings is null)
            return;
        _lightingSettings.SetAllMode(chosen.Value);
        _ = SaveLightingAsync();
    }

    private async Task SaveLightingAsync()
    {
        if (_lightingSettings is null)
            return;
        _lastLightingEdit = DateTime.UtcNow;
        var result = await LightingClient.SetAsync(_lightingSettings.Clone());
        _lastLightingEdit = DateTime.UtcNow;
        if (result.Status is not null)
        {
            // La respuesta ya trae lo guardado; se aplica y se mantiene la espera para que un refresco
            // pedido antes del cambio no lo deshaga.
            _lastLightingEdit = DateTime.MinValue;
            ApplyLighting(result.Status);
            _lastLightingEdit = DateTime.UtcNow;
        }
    }

    // ---------- Ventiladores, memoria y discos ----------

    public IReadOnlyList<FanRowItem> Fans
    {
        get => _fans;
        private set
        {
            if (Set(ref _fans, value))
                OnPropertyChanged(nameof(NoFans));
                OnPropertyChanged(nameof(FanSummary));
                OnPropertyChanged(nameof(HasFanSummary));
        }
    }

    public bool NoFans => _fans.Count == 0;

    /// <summary>
    /// Línea bajo los ventiladores: «Todo en orden» solo si las reglas de los avisos no ven ningún problema ahora;
    /// si no, el problema más grave en amarillo o rojo.
    /// </summary>
    public string FanSummary => SystemHealth.Summary(_health, _fans.Count(f => f.HasBar));

    public Brush FanSummaryBrush => _health.Count == 0 ? Res("Brush.Good")
        : _health[0].Level == HealthLevel.Critical ? Res("Brush.Critical") : Res("Brush.Warning");

    public string? FanSummaryDetail => _health.Count > 1 ? string.Join("\n", _health.Select(h => h.Text)) : null;

    private IReadOnlyList<HealthIssue> _health = [];

    private void UpdateHealth(SensorSummary? summary)
    {
        var input = new AlertInput(_fanStatus is not null || summary is not null,
            summary?.Cpu?.Temperature?.Value, summary?.Gpu?.Temperature?.Value, AlertMonitor.FanInputs(_fanStatus));
        _health = SystemHealth.Check(input, _fanStatus?.ThermalOverride == true, _fanStatus?.SensorsLost == true, App.UiSettings.Alerts);
        OnPropertyChanged(nameof(FanSummary));
        OnPropertyChanged(nameof(FanSummaryBrush));
        OnPropertyChanged(nameof(FanSummaryDetail));
    }

    public bool HasFanSummary => _fans.Count > 0;

    /// <summary>Recordatorio de que se pueden nombrar los ventiladores, mientras queden sin nombre.</summary>
    public string? FanHint { get => _fanHint; private set { if (Set(ref _fanHint, value)) OnPropertyChanged(nameof(HasFanHint)); } }

    public bool HasFanHint => FanHint is not null;

    public string MemoryUsed { get => _memoryUsed; private set => Set(ref _memoryUsed, value); }
    public string MemoryTotal { get => _memoryTotal; private set => Set(ref _memoryTotal, value); }
    public string MemoryFree { get => _memoryFree; private set => Set(ref _memoryFree, value); }

    /// <summary>Cuadritos de la memoria: encendidos los que están en uso.</summary>
    public IReadOnlyList<bool> MemoryBlockList { get => _memoryBlocks; private set => Set(ref _memoryBlocks, value); }

    public IReadOnlyList<DriveItem> Drives { get => _drives; private set => Set(ref _drives, value); }

    /// <summary>Un ciclo: lectura actual + historial de las cifras grandes.</summary>
    public async Task<int?> RefreshAsync()
    {
        // Las luces no dependen de los sensores: se piden aunque aún no haya lectura.
        if (ShowLighting)
            ApplyLighting(await LightingClient.GetStatusAsync());

        var snapshot = await SensorClient.GetSnapshotAsync();
        if (snapshot is null)
        {
            Notice = App.Connection.IsConnected
                ? App.Connection.Status?.HardwareNote ?? "Buscando el hardware…"
                : "El servicio de Aethervents no está en marcha: no hay datos de sensores. Pulsa «Iniciar servicio», abajo.";
            if (!App.Connection.IsConnected)
            {
                _fanStatus = null;
                UpdateHealth(null);
            }
            return null;
        }

        Notice = App.Connection.Status?.HardwareNote;
        _fanStatus = await FanClient.GetStatusAsync();
        var summary = SensorSummary.From(snapshot);
        Apply(summary);
        UpdateHealth(summary);
        UpdateFanModes();
        UpdatedText = $"Actualizado cada {snapshot.IntervalMs / 1000.0:0.#} s";

        // Sin líneas visibles no se pide el historial.
        if (Layout.ShowCharts && Tiles.Count > 0)
            await RefreshLinesAsync();
        return snapshot.IntervalMs;
    }

    private void Apply(SensorSummary summary)
    {
        var accent = Res("Brush.Accent");
        var orange = SensorFormat.SeriesBrushes[1];
        var blue = SensorFormat.SeriesBrushes[0];

        _cpuTemp.Set(summary.Cpu?.Temperature, Sub(summary.Cpu?.Name, summary.Cpu?.Temperature?.Max is { } cm ? $"máx. {cm:0} °C" : null));
        _cpuTemp.Brush = orange;
        _cpuTemp.Level = summary.Cpu?.Temperature?.Value is null ? null : SensorFormat.LevelBrush(summary.Cpu.Temperature, HardwareKind.Cpu);
        _gpuTemp.Set(summary.Gpu?.Temperature, Sub(summary.Gpu?.Name, summary.Gpu?.Temperature?.Max is { } gm ? $"máx. {gm:0} °C" : null));
        _gpuTemp.Brush = blue;
        _gpuTemp.Level = summary.Gpu?.Temperature?.Value is null ? null : SensorFormat.LevelBrush(summary.Gpu.Temperature, HardwareKind.Gpu);
        _cpuLoad.Set(summary.Cpu?.Load, Sub(Value(summary.Cpu?.Clock), Value(summary.Cpu?.Power)));
        _cpuLoad.Brush = accent;
        _gpuLoad.Set(summary.Gpu?.Load, Sub(Value(summary.Gpu?.Clock), Value(summary.Gpu?.Power)));
        _gpuLoad.Brush = accent;

        if (summary.Memory is { } mem && mem.Used?.Value is { } used && mem.TotalGb is { } total && total > 0)
        {
            MemoryUsed = used.ToString("0.0", Es);
            MemoryTotal = $"de {total:0} GB en uso";
            MemoryFree = $"{Math.Max(0, total - used).ToString("0.0", Es)} GB libres";
            int on = (int)Math.Round(used / total * MemoryBlocks);
            MemoryBlockList = Enumerable.Range(0, MemoryBlocks).Select(i => i < on).ToArray();
        }
        else
        {
            MemoryUsed = SensorFormat.Value(summary.Memory?.Load);
            MemoryTotal = "en uso";
            MemoryFree = "";
            int on = (int)Math.Round((summary.Memory?.Load?.Value ?? 0) / 100f * MemoryBlocks);
            MemoryBlockList = Enumerable.Range(0, MemoryBlocks).Select(i => i < on).ToArray();
        }

        ApplyFans(summary.Fans);

        Drives = summary.Drives
            .Select(d => new DriveItem(
                d.Name,
                d.UsedSpace?.Value is { } u ? $"{u:0} % ocupado" : "Espacio ocupado: sin dato",
                d.UsedSpace?.Value ?? 0,
                d.UsedSpace?.Value is not null,
                SensorFormat.Value(d.Temperature),
                SensorFormat.LevelBrush(d.Temperature, HardwareKind.Storage)))
            .ToArray();
    }

    private static string? Value(SensorReading? reading) => reading?.Value is null ? null : SensorFormat.Value(reading);

    private static string Sub(string? a, string? b) =>
        string.Join(" · ", new[] { a, b }.Where(x => !string.IsNullOrEmpty(x)));

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>
    /// Una fila por ventilador o grupo (los unidos van juntos), con su nombre y la velocidad que le da
    /// el servicio. Los ocultos y los marcados «sin conectar» no salen. Orden: placa, bomba al final, gráfica.
    /// </summary>
    private void ApplyFans(FanReading[] fans)
    {
        var prefs = SensorPreferencesService.Instance.Current;
        var channels = _fanStatus?.Channels ?? [];
        var byFanId = channels.Where(c => c.FanId is not null).ToDictionary(c => c.FanId!, StringComparer.Ordinal);
        var membersByLeader = channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
        var accent = Res("Brush.Accent");
        var good = Res("Brush.Good");
        var neutral = Res("Brush.TextSecondary");

        var rows = new List<(int Order, string Name, FanRowItem Item)>();
        bool anyUnnamed = false;
        foreach (var fan in fans)
        {
            var role = prefs.RoleOf(fan.Sensor.Id);
            if (role == FanRole.Unused)
                continue;

            float?[] rpms = [fan.Sensor.Value];
            FanChannelInfo? channel = null;
            bool everSpun = true;
            if (byFanId.TryGetValue(fan.Sensor.Id, out var ch))
            {
                if (ch.GroupLeader is not null)
                    continue; // unido a otro: sale en la fila de su grupo
                var members = membersByLeader[ch.ControlId].ToArray();
                if (FanVisibility.IsHidden(ch, members))
                    continue;
                rpms = members.Select(m => m.Rpm).Prepend(fan.Sensor.Value).ToArray();
                channel = ch;
                // Las gráficas paran los ventiladores en reposo: ahí 0 RPM es normal, no «sin ventilador».
                everSpun = ch.IsGpu || ch.EverSpun || members.Any(m => m.EverSpun);
            }

            bool pump = role == FanRole.Pump || channel?.LockReason is not null;
            int order = fan.Hardware == HardwareKind.Gpu ? 2 : pump ? 1 : 0;
            anyUnnamed |= !prefs.Names.ContainsKey(fan.Sensor.Id);

            string name = prefs.DisplayName(fan.Sensor.Id, fan.Sensor.Name, SensorKind.Fan);
            string rpm = FanRpmText.For(rpms, channel?.Duty, everSpun).Line;
            double percent = channel?.Duty ?? 0;
            bool empty = !everSpun && channel is not null && FanSlots.IsEmpty(channel, membersByLeader[channel.ControlId]);
            if (empty)
                percent = 0;
            rows.Add((order, name, new FanRowItem(name, pump && !empty ? channel?.Duty ?? 100 : percent, pump && !empty ? good : channel?.Target is not null && !empty ? accent : neutral,
                rpm, !empty && (pump || channel?.Duty is not null))));
        }

        Fans = rows.OrderBy(r => r.Order).ThenBy(r => r.Name, StringComparer.CurrentCulture).Select(r => r.Item).ToArray();
        FanHint = anyUnnamed ? "Ponles nombre en Ventiladores, con el lápiz de cada uno." : null;
    }

    private async Task RefreshLinesAsync()
    {
        var tiles = Tiles.Where(t => t.SensorId is not null).ToArray();
        if (tiles.Length == 0)
            return;
        var history = await SensorClient.GetHistoryAsync(tiles.Select(t => t.SensorId!).Distinct().ToArray(), ChartSeconds);
        if (history is null)
            return;
        foreach (var tile in tiles)
            tile.Values = history.Series.FirstOrDefault(s => s.SensorId == tile.SensorId)?.Values;
    }
}
