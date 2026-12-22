using System.Windows.Media;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Un sensor de temperatura del desplegable «Sensor».</summary>
public sealed record SensorChoice(string Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Una curva que puede entrar en la mezcla abierta: una tarjeta con su miniatura.</summary>
public sealed class MixChoice(FanCurveDef curve, Func<MixChoice, bool, bool> onToggled) : ObservableObject
{
    private static readonly Brush Idle = Frozen("#8A8F9C");
    private bool _isChecked;
    private Brush _lineBrush = Idle;

    public FanCurveDef Curve { get; } = curve;
    public IReadOnlyList<FanCurvePoint> Points => Curve.Points;
    /// <summary>Qué temperatura sigue.</summary>
    public string SourceText { get; } = curve.Source switch
    {
        FanTempSource.Cpu => "Mira la CPU",
        FanTempSource.Gpu => "Mira la GPU",
        FanTempSource.Max => "Mira la más alta",
        FanTempSource.Auto when curve.BuiltIn => "De serie",
        FanTempSource.Auto => "Según el ventilador",
        _ => FanCurves.LabelOf(curve),
    };

    /// <summary>Color de su línea en la gráfica de la mezcla. Gris si no entra.</summary>
    public Brush LineBrush { get => _lineBrush; set => Set(ref _lineBrush, value); }

    public void ClearBrush() => LineBrush = Idle;

    internal static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public string Id => Curve.Id;
    public string Name => Curve.Name;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value)
                return;
            if (onToggled(this, value))
                _isChecked = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Marca desde lo guardado, sin guardar otra vez.</summary>
    public void SetQuietly(bool value) => Set(ref _isChecked, value, nameof(IsChecked));
}

/// <summary>Una curva dentro de la mezcla abierta: su línea, la temperatura que mira y lo que pide ahora.</summary>
public sealed record MixLine(string Name, IReadOnlyList<FanCurvePoint> Points, Brush Brush, float? Temperature, float? Duty, bool Wins = false)
{
    public string NowText => Duty is null ? "sin temperatura" : $"{Temperature:0} °C → {Duty:0} %";
}

// Ventiladores: respuesta de la curva, sensor que sigue, mezclas y simulación (B3).
public sealed partial class FanControlViewModel
{
    private FanRiseDelay _curveRise;
    private FanFallSpeed _curveFall;
    private float _curveMargin;
    private string? _curveSensorId;
    private string[]? _curveMixIds;
    private FanTemperatures _temperatures = FanTemperatures.None;
    private IReadOnlyList<SensorChoice> _sensorChoices = [];
    private IReadOnlyList<MixChoice> _mixChoices = [];
    private double _simulatedTemperature = 60;
    private string _simulationText = "";

    // ---------- Respuesta ----------

    public IReadOnlyList<ChoiceOption<FanRiseDelay>> RiseOptions { get; }
    public IReadOnlyList<ChoiceOption<FanFallSpeed>> FallOptions { get; }
    public IReadOnlyList<ChoiceOption<float>> MarginOptions { get; }

    private void OnRiseChosen(ChoiceOption<FanRiseDelay> chosen)
    {
        Uncheck(RiseOptions, chosen);
        _curveRise = chosen.Value;
        ResponseChanged();
    }

    private void OnFallChosen(ChoiceOption<FanFallSpeed> chosen)
    {
        Uncheck(FallOptions, chosen);
        _curveFall = chosen.Value;
        ResponseChanged();
    }

    private void OnMarginChosen(ChoiceOption<float> chosen)
    {
        Uncheck(MarginOptions, chosen);
        _curveMargin = chosen.Value;
        ResponseChanged();
    }

    private static void Uncheck<T>(IReadOnlyList<ChoiceOption<T>> options, ChoiceOption<T> chosen)
    {
        foreach (var option in options)
            if (option != chosen)
                option.IsChecked = false;
    }

    private bool _showAdvanced;

    /// <summary>«Avanzado» desplegado: respuesta de la curva y simulación.</summary>
    public bool ShowAdvanced
    {
        get => _showAdvanced;
        set => Set(ref _showAdvanced, value);
    }

    /// <summary>Lo que hay elegido dentro de «Avanzado», para verlo sin desplegarlo.</summary>
    public string AdvancedSummary => _curveBuiltIn
        ? "Probar una temperatura"
        : FanCurves.ResponseSummary(new FanCurveDef("", "", _curveSource, [], Rise: _curveRise, Fall: _curveFall, Margin: _curveMargin, MixIds: _curveMixIds));

    private void ResponseChanged()
    {
        OnPropertyChanged(nameof(AdvancedSummary));
        if (_updatingCurve || _curveBuiltIn)
            return;
        _lastCurveEdit = DateTime.UtcNow;
        SaveSelectedCurve();
    }

    /// <summary>Pasa al editor la respuesta, el sensor y la mezcla de la curva elegida.</summary>
    private void LoadResponse(FanCurveDef curve)
    {
        _curveRise = curve.Rise;
        _curveFall = curve.Fall;
        _curveMargin = curve.Margin;
        _curveSensorId = curve.SensorId;
        _curveMixIds = curve.MixIds;
        foreach (var option in RiseOptions)
            option.IsChecked = option.Value == curve.Rise;
        foreach (var option in FallOptions)
            option.IsChecked = option.Value == curve.Fall;
        foreach (var option in MarginOptions)
            option.IsChecked = option.Value == curve.Margin;
        EnsureSensorListed();
        MarkMixChoices();
        foreach (var name in new[]
                 {
                     nameof(CurveIsMix), nameof(CurveHasPoints), nameof(ShowCurveSource), nameof(ShowSensorPicker),
                     nameof(SelectedSensor), nameof(CurveHint), nameof(AdvancedSummary),
                 })
            OnPropertyChanged(name);
    }

    // ---------- Sensor ----------

    public bool ShowSensorPicker => ShowCurveSource && _curveSource == FanTempSource.Sensor;

    /// <summary>Todas las temperaturas que da el equipo, con el nombre que les haya puesto el usuario.</summary>
    public IReadOnlyList<SensorChoice> SensorChoices
    {
        get => _sensorChoices;
        private set
        {
            _swappingSensors = true;
            OnPropertyChanged(nameof(SelectedSensor));
            Set(ref _sensorChoices, value);
            _swappingSensors = false;
            OnPropertyChanged(nameof(SelectedSensor));
        }
    }

    private bool _swappingSensors;

    public SensorChoice? SelectedSensor
    {
        get => _swappingSensors ? null : SensorChoices.FirstOrDefault(s => s.Id == _curveSensorId);
        set
        {
            // Al cambiar la lista, el desplegable manda un null que no es una elección del usuario.
            if (_swappingSensors || value is null || value.Id == _curveSensorId)
                return;
            _curveSensorId = value.Id;
            OnPropertyChanged();
            UpdateCurveTemperature();
            ResponseChanged();
        }
    }

    internal void ApplySensors(SensorSnapshot snapshot)
    {
        _temperatures = FanTemperatures.From(snapshot);
        var prefs = SensorPreferencesService.Instance.Current;
        var choices = snapshot.Sensors
            .Where(s => s.Kind == SensorKind.Temperature && s.Value is not null)
            .Select(s => new SensorChoice(s.Id,
                $"{SensorNames.Hardware(snapshot.Hardware[s.Hw].Name)} · {prefs.DisplayName(s.Id, s.Name, s.Kind)}"))
            .ToList();
        if (choices.SequenceEqual(SensorChoices.Where(c => c.Label != MissingSensor)))
            return;
        SensorChoices = choices;
        EnsureSensorListed();
        OnPropertyChanged(nameof(SelectedSensor));
    }

    private const string MissingSensor = "Sensor que ahora no da lectura";

    /// <summary>El sensor guardado sigue en la lista aunque ahora no dé lectura.</summary>
    private void EnsureSensorListed()
    {
        var known = SensorChoices.Where(c => c.Label != MissingSensor || c.Id == _curveSensorId).ToList();
        if (_curveSensorId is { } id && known.All(c => c.Id != id))
            known.Add(new SensorChoice(id, MissingSensor));
        if (!known.SequenceEqual(SensorChoices))
            SensorChoices = known;
    }

    // ---------- Mezcla ----------

    public bool CurveIsMix => _curveMixIds is { Length: > 0 };
    public bool CurveHasPoints => !CurveIsMix;

    public IReadOnlyList<MixChoice> MixChoices { get => _mixChoices; private set => Set(ref _mixChoices, value); }

    /// <summary>Una mezcla nueva empieza con las dos primeras curvas propias o, si no hay, con dos de serie.</summary>
    private FanCurveDef NewMix()
    {
        var ids = Curves.Where(c => !c.BuiltIn && !c.IsMix).Select(c => c.Id).Concat(["balanced", "silent"]).Take(FanCurves.MinMix).ToArray();
        return new FanCurveDef("", NextName("Mezcla"), FanTempSource.Auto, FanCurves.DefaultCustom(), MixIds: ids);
    }

    private void RebuildMixChoices()
    {
        MixChoices = Curves.Where(c => !c.IsMix).Select(c => new MixChoice(c, OnMixToggled)).ToArray();
        MarkMixChoices();
    }

    private void MarkMixChoices(MixChoice? except = null)
    {
        // Cada curva de la mezcla, con su color (en el orden en que se eligieron).
        var ids = _curveMixIds ?? [];
        foreach (var choice in MixChoices)
        {
            int index = Array.IndexOf(ids, choice.Id);
            if (choice != except) // el que se acaba de pulsar se marca solo
                choice.SetQuietly(index >= 0);
            if (index >= 0)
                choice.LineBrush = MixBrushes[index % MixBrushes.Length];
            else
                choice.ClearBrush();
        }
        MixHint = $"{ids.Length} de {FanCurves.MaxMix} elegidas";
        MixHintIsWarning = false;
        UpdateMix();
    }

    private static readonly Brush[] MixBrushes = [MixChoice.Frozen("#A78BFA"), MixChoice.Frozen("#22B8CF"), MixChoice.Frozen("#F59E0B")];

    private string _mixHint = "";
    private bool _mixHintIsWarning;
    private IReadOnlyList<MixLine> _mixLines = [];
    private string _mixResult = "", _mixWinner = "";

    /// <summary>«2 de 3 elegidas», o por qué no se puede añadir o quitar.</summary>
    public string MixHint { get => _mixHint; private set => Set(ref _mixHint, value); }
    public bool MixHintIsWarning { get => _mixHintIsWarning; private set => Set(ref _mixHintIsWarning, value); }

    /// <summary>Las curvas de la mezcla con lo que pide cada una ahora mismo.</summary>
    public IReadOnlyList<MixLine> MixLines { get => _mixLines; private set => Set(ref _mixLines, value); }

    /// <summary>La velocidad que daría la mezcla ahora («62 %»).</summary>
    public string MixResult { get => _mixResult; private set => Set(ref _mixResult, value); }
    public string MixWinner { get => _mixWinner; private set => Set(ref _mixWinner, value); }

    private void UpdateMix()
    {
        if (!CurveIsMix)
        {
            MixLines = [];
            return;
        }
        var lines = _curveMixIds!
            .Select(id => MixChoices.FirstOrDefault(c => c.Id == id))
            .OfType<MixChoice>()
            .Select(c =>
            {
                float? temp = c.Curve.Source is FanTempSource.Disk or FanTempSource.Sensor
                    ? _temperatures.For(c.Curve, isGpuFan: false, out _)
                    : FanCurves.Temperature(c.Curve.Source, isGpuFan: false, _status?.CpuTemperature, _status?.GpuTemperature);
                return new MixLine(c.Name, c.Points, c.LineBrush, temp, FanCurves.DutyFor(c.Points, temp));
            })
            .ToArray();
        var top = lines.Where(l => l.Duty is not null).MaxBy(l => l.Duty);
        MixLines = lines.Select(l => l with { Wins = ReferenceEquals(l, top) }).ToArray();
        MixResult = top is null ? "—" : $"{top.Duty:0} %";
        MixWinner = top is null ? "Esperando las temperaturas…" : $"Ahora manda «{top.Name}»";
    }

    /// <summary>Añade o quita una curva de la mezcla. Devuelve false si se saldría de 2 o 3.</summary>
    private bool OnMixToggled(MixChoice choice, bool add)
    {
        var ids = (_curveMixIds ?? []).Where(id => id != choice.Id).ToList();
        if (add)
            ids.Add(choice.Id);
        if (ids.Count is < FanCurves.MinMix or > FanCurves.MaxMix)
        {
            MixHint = add
                ? $"Como mucho {FanCurves.MaxMix}: quita una antes de añadir otra."
                : $"Como mínimo {FanCurves.MinMix}: añade otra antes de quitar esta.";
            MixHintIsWarning = true;
            return false;
        }
        Error = null;
        _curveMixIds = [.. ids];
        MarkMixChoices(except: choice);
        ResponseChanged();
        return true;
    }

    // ---------- Simular ----------

    /// <summary>Temperatura de prueba: solo enseña qué velocidad daría la curva, no cambia ningún ventilador.</summary>
    public double SimulatedTemperature
    {
        get => _simulatedTemperature;
        set
        {
            if (Set(ref _simulatedTemperature, Math.Round(value)))
                UpdateSimulation();
        }
    }

    public string SimulationText { get => _simulationText; private set => Set(ref _simulationText, value); }

    private void UpdateSimulation() =>
        SimulationText = _curvePoints is { } points && FanCurves.DutyFor(points, (float)_simulatedTemperature) is { } duty
            ? $"A {_simulatedTemperature:0} °C irían al {duty:0} %"
            : "";
}
