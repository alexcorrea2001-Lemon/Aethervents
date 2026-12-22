using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Un sensor de temperatura del desplegable «Sensor».</summary>
public sealed record SensorChoice(string Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Una curva que puede entrar en la mezcla abierta.</summary>
public sealed class MixChoice(string id, string name, Func<MixChoice, bool, bool> onToggled) : ObservableObject
{
    private bool _isChecked;

    public string Id { get; } = id;
    public string Name { get; } = name;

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
    public IReadOnlyList<SensorChoice> SensorChoices { get => _sensorChoices; private set => Set(ref _sensorChoices, value); }

    public SensorChoice? SelectedSensor
    {
        get => SensorChoices.FirstOrDefault(s => s.Id == _curveSensorId);
        set
        {
            // Al cambiar la lista, el desplegable manda un null que no es una elección del usuario.
            if (value is null || value.Id == _curveSensorId)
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
        MixChoices = Curves.Where(c => !c.IsMix).Select(c => new MixChoice(c.Id, c.Name, OnMixToggled)).ToArray();
        MarkMixChoices();
    }

    private void MarkMixChoices()
    {
        foreach (var choice in MixChoices)
            choice.SetQuietly(_curveMixIds?.Contains(choice.Id) == true);
    }

    /// <summary>Añade o quita una curva de la mezcla. Devuelve false si se saldría de 2 o 3.</summary>
    private bool OnMixToggled(MixChoice choice, bool add)
    {
        var ids = (_curveMixIds ?? []).Where(id => id != choice.Id).ToList();
        if (add)
            ids.Add(choice.Id);
        if (ids.Count is < FanCurves.MinMix or > FanCurves.MaxMix)
        {
            Error = $"Una mezcla lleva {FanCurves.MinMix} o {FanCurves.MaxMix} curvas."
                + (add ? " Quita una antes de añadir otra." : " Añade otra antes de quitar esta.");
            return false;
        }
        Error = null;
        _curveMixIds = [.. ids];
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
