using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>
/// Fila de un sensor en la tabla de Monitoring. Se puede editar (nombre, función del ventilador y
/// visibilidad) con el lápiz; los cambios se guardan al cerrar el editor.
/// </summary>
public sealed class SensorRowViewModel : ObservableObject
{
    private readonly SensorPreferencesService _prefs;
    private readonly Action<SensorRowViewModel> _onSelectionChanged;
    private readonly Action<SensorRowViewModel> _onEdited;
    private string _displayName;
    private string _editName;
    private string _value = "—";
    private string _min = "—";
    private string _max = "—";
    private float? _current;
    private Brush? _valueBrush;
    private double _barPercent;
    private Brush? _barBrush;
    private string _avg = "—";
    private IReadOnlyList<float?>? _spark;
    private Brush? _seriesBrush;
    private bool _isSelected;
    private bool _isVisible = true;
    private bool _isDimmed;
    private bool _isEditing;
    private bool _initializing;
    private FanRole _role;

    public SensorRowViewModel(SensorReading reading, HardwareKind hardware, SensorPreferencesService prefs,
        Action<SensorRowViewModel> onSelectionChanged, Action<SensorRowViewModel> onEdited)
    {
        _prefs = prefs;
        _onSelectionChanged = onSelectionChanged;
        _onEdited = onEdited;

        Id = reading.Id;
        Name = reading.Name;
        Kind = reading.Kind;
        Hardware = hardware;
        KindText = SensorFormat.KindName(reading.Kind);
        IsNoise = SensorNaming.IsNoise(hardware, reading.Kind, reading.Name);

        _displayName = prefs.Current.DisplayName(Id, Name, Kind);
        _editName = prefs.Current.Names.TryGetValue(Id, out var custom) ? custom : "";
        _role = prefs.Current.RoleOf(Id);

        ToggleEditCommand = new RelayCommand(_ => IsEditing = !IsEditing);
        if (IsFan)
            RoleOptions = CreateRoleOptions();
    }

    /// <summary>Qué ventiladores existen de verdad (los controles de los que no, no se enseñan).</summary>
    public static FanPresence Fans { get; } = new();

    public string Id { get; }
    /// <summary>Nombre original del sensor, tal como lo da el hardware.</summary>
    public string Name { get; }
    public SensorKind Kind { get; }
    public HardwareKind Hardware { get; }
    public string KindText { get; }
    public bool IsNoise { get; }
    public bool IsFan => Kind == SensorKind.Fan;
    public bool HasValue { get; private set; }
    public string OriginalNameText => $"Nombre original: {Name}";
    public RelayCommand ToggleEditCommand { get; }
    public IReadOnlyList<ChoiceOption<FanRole>>? RoleOptions { get; }

    public string DisplayName { get => _displayName; private set => Set(ref _displayName, value); }
    public string Value { get => _value; private set => Set(ref _value, value); }
    public string Min { get => _min; private set => Set(ref _min, value); }
    public string Max { get => _max; private set => Set(ref _max, value); }
    public Brush? ValueBrush { get => _valueBrush; private set => Set(ref _valueBrush, value); }

    /// <summary>Barra fina del Resumen (0–100), según el tipo de sensor.</summary>
    public double BarPercent { get => _barPercent; private set => Set(ref _barPercent, value); }
    public Brush? BarBrush { get => _barBrush; private set => Set(ref _barBrush, value); }
    public bool HasBar => Kind is not (SensorKind.Voltage or SensorKind.Data);

    /// <summary>Media de los últimos 10 minutos (Detalle).</summary>
    public string Avg { get => _avg; private set => Set(ref _avg, value); }

    /// <summary>Valores de los últimos 10 minutos para la línea pequeña (Detalle).</summary>
    public IReadOnlyList<float?>? Spark { get => _spark; private set => Set(ref _spark, value); }

    public void SetHistory(float?[]? values)
    {
        Spark = values;
        var present = values?.Where(v => v is not null).Select(v => v!.Value).ToArray() ?? [];
        Avg = present.Length == 0 ? "—" : SensorFormat.Value(Kind, present.Average());
    }

    /// <summary>Resultado de los filtros de la pantalla.</summary>
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    /// <summary>Oculto por el usuario o por la regla de ruido, pero visible porque «Mostrar ocultos» está activo.</summary>
    public bool IsDimmed { get => _isDimmed; set => Set(ref _isDimmed, value); }

    /// <summary>Color de su línea en la gráfica, o null si no está seleccionado.</summary>
    public Brush? SeriesBrush { get => _seriesBrush; set => Set(ref _seriesBrush, value); }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value))
                _onSelectionChanged(this);
        }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (!Set(ref _isEditing, value))
                return;
            if (!value)
                _prefs.Save();
        }
    }

    /// <summary>Nombre elegido por el usuario. Vacío significa usar el original.</summary>
    public string EditName
    {
        get => _editName;
        set
        {
            if (!Set(ref _editName, value))
                return;
            _prefs.Current.SetName(Id, value);
            _onEdited(this);
        }
    }

    /// <summary>Si el sensor aparece en las listas. Por defecto depende de la regla de ruido.</summary>
    public bool IsShown
    {
        get
        {
            // El canal de control de un ventilador que no existe enseña lo que dejó la BIOS: se oculta salvo que el usuario lo fuerce.
            if (Kind == SensorKind.Control && !_prefs.Current.Visibility.ContainsKey(Id) && !Fans.ControlHasFan(Id))
                return false;
            return _prefs.Current.IsVisible(Id, IsNoise);
        }
        set
        {
            _prefs.Current.SetVisible(Id, value, IsNoise);
            OnPropertyChanged();
            _onEdited(this);
        }
    }

    /// <summary>Explicación breve según la lectura y la función elegida (solo ventiladores).</summary>
    public string? FanHint
    {
        get
        {
            if (!IsFan)
                return null;
            if (_role == FanRole.Pump)
                return "La bomba solo se vigila: Aethervents nunca la controlará.";
            if (_current is > 3000f)
                return "Gira a más de 3.000 RPM: es lo normal en una bomba de refrigeración líquida y poco habitual en un ventilador de caja.";
            if (_current is 0f)
                return "Marca 0 RPM: puede que no haya nada conectado a este cabezal o que el ventilador esté parado.";
            return null;
        }
    }

    public bool HasFanHint => FanHint is not null;

    /// <summary>Cambia la selección sin avisar (para restaurarla o rechazarla).</summary>
    public void SetSelectedSilently(bool value)
    {
        _isSelected = value;
        OnPropertyChanged(nameof(IsSelected));
    }

    /// <summary>Recalcula el nombre mostrado (el control de un ventilador depende del nombre del ventilador).</summary>
    public void RefreshDisplayName() => DisplayName = _prefs.Current.DisplayName(Id, Name, Kind);

    public void Update(SensorReading reading)
    {
        HasValue = reading.Value is not null;
        _current = reading.Value;
        // Solo la placa: la gráfica para sus ventiladores en reposo, y ahí 0 RPM no significa que no existan.
        if (Kind == SensorKind.Fan && Hardware is (HardwareKind.SuperIo or HardwareKind.Motherboard))
            Fans.Observe(Id, reading.Value, reading.Max);
        Value = SensorFormat.Value(reading.Kind, reading.Value);
        Min = SensorFormat.Value(reading.Kind, reading.Min);
        Max = SensorFormat.Value(reading.Kind, reading.Max);
        ValueBrush = SensorFormat.LevelBrush(reading, Hardware);
        float v = reading.Value ?? 0;
        BarPercent = Math.Clamp(Kind switch
        {
            SensorKind.Temperature or SensorKind.Load or SensorKind.Control => v,
            SensorKind.Fan => v / Math.Max(reading.Max ?? 0, 3000f) * 100,
            SensorKind.Clock or SensorKind.Power => reading.Max is float max && max > 0 ? v / max * 100 : 0,
            _ => 0,
        }, 0, 100);
        BarBrush = Kind switch
        {
            SensorKind.Temperature => ValueBrush,
            SensorKind.Fan or SensorKind.Control => SensorFormat.SeriesBrushes[2],
            SensorKind.Clock => SensorFormat.SeriesBrushes[5],
            SensorKind.Power => SensorFormat.SeriesBrushes[1],
            _ => (Brush)Application.Current.FindResource("Brush.Accent"),
        };
        if (IsFan)
        {
            OnPropertyChanged(nameof(FanHint));
            OnPropertyChanged(nameof(HasFanHint));
        }
    }

    private IReadOnlyList<ChoiceOption<FanRole>> CreateRoleOptions()
    {
        _initializing = true;
        var options = new List<ChoiceOption<FanRole>>
        {
            new("Sin clasificar", FanRole.Unspecified, OnRoleChosen),
            new("Caja", FanRole.Case, OnRoleChosen),
            new("CPU / radiador", FanRole.Cpu, OnRoleChosen),
            new("Bomba", FanRole.Pump, OnRoleChosen),
            new("Sin conectar", FanRole.Unused, OnRoleChosen),
        };
        foreach (var option in options)
            option.IsChecked = option.Value == _role;
        _initializing = false;
        return options;
    }

    private void OnRoleChosen(ChoiceOption<FanRole> chosen)
    {
        if (_initializing)
            return;

        // Sin GroupName (cada fila es un grupo aparte), la exclusión la hace el ViewModel.
        foreach (var option in RoleOptions!)
            if (option != chosen)
                option.IsChecked = false;

        _role = chosen.Value;
        _prefs.Current.SetRole(Id, _role);
        OnPropertyChanged(nameof(FanHint));
        OnPropertyChanged(nameof(HasFanHint));
        _onEdited(this);
    }
}
