using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

// Ventiladores: biblioteca de curvas (elegir, editar, guardar y crear).
public sealed partial class FanControlViewModel
{
    // ---------- Biblioteca de curvas ----------

    private FanCurveDef[] Curves => _status?.Curves ?? [.. FanCurves.BuiltIns];

    private FanCurveDef? SelectedCurve => Curves.FirstOrDefault(c => c.Id == _selectedCurveId);

    /// <summary>Pestañas de las curvas de serie.</summary>
    public IReadOnlyList<ChoiceOption<string>> BuiltInOptions { get => _builtInOptions; private set => Set(ref _builtInOptions, value); }

    /// <summary>Pestañas de las curvas propias.</summary>
    public IReadOnlyList<ChoiceOption<string>> UserOptions
    {
        get => _userOptions;
        private set
        {
            if (Set(ref _userOptions, value))
                OnPropertyChanged(nameof(HasUserCurves));
        }
    }

    public bool HasUserCurves => UserOptions.Count > 0;

    private IEnumerable<ChoiceOption<string>> CurveOptions => BuiltInOptions.Concat(UserOptions);

    /// <summary>Qué hace la curva de serie elegida.</summary>
    public string? CurveDescription => _curveBuiltIn
        ? $"{FanCurves.Description(_selectedCurveId)} Los ventiladores de la gráfica reaccionan a la GPU; los demás, a la temperatura más alta entre CPU y GPU."
        : null;

    public IReadOnlyList<ChoiceOption<FanTempSource>> SourceOptions { get; }

    public bool CurveIsEditable => !_curveBuiltIn;

    /// <summary>Una curva propia con puntos y temperatura (las mezclas no tienen).</summary>
    public bool ShowCurveSource => CurveIsEditable && !CurveIsMix;

    public string CurveName
    {
        get => _curveName;
        set
        {
            if (!Set(ref _curveName, value) || _updatingCurve || _curveBuiltIn)
                return;
            _lastCurveEdit = DateTime.UtcNow;
            _nameDebounce.Stop();
            _nameDebounce.Start();
        }
    }

    public string CurveSourceText => FanCurves.SourceDescription(_curveSource);

    public string CurveHint => CurveIsMix
        ? "Cada curva mira su propia temperatura (el punto de su línea) y el ventilador va a la velocidad más alta. Para cambiar una, ábrela arriba."
        : _curveBuiltIn
        ? "Las curvas de serie no se pueden cambiar. Pulsa «Duplicar» para crear tu versión y editarla."
        : "Arrastra los puntos. Doble clic en un hueco añade un punto; clic derecho en un punto lo quita. Nunca baja del 20 %; si un ventilador se para a tan poca velocidad, vuelve a la BIOS y te avisa.";

    /// <summary>Puntos de la curva elegida. El editor los cambia y aquí se guardan en el servicio.</summary>
    public FanCurvePoint[]? CurvePoints
    {
        get => _curvePoints;
        set
        {
            if (!Set(ref _curvePoints, value) || _updatingCurve || _curveBuiltIn || value is null)
                return;
            _lastCurveEdit = DateTime.UtcNow;
            SaveSelectedCurve();
        }
    }

    public double? CurveTemperature { get => _curveTemperature; private set => Set(ref _curveTemperature, value); }

    public string CurveTemperatureText { get => _curveTemperatureText; private set { if (Set(ref _curveTemperatureText, value)) OnPropertyChanged(nameof(HasCurveTemperatureText)); } }

    public bool HasCurveTemperatureText => CurveTemperatureText.Length > 0;

    private void OnCurveChosen(ChoiceOption<string> chosen)
    {
        foreach (var option in CurveOptions)
            if (option != chosen)
                option.IsChecked = false;
        _selectedCurveId = chosen.Value;
        if (!_updatingCurve)
            ShowSelectedCurve(force: true);
    }

    private void OnSourceChosen(ChoiceOption<FanTempSource> chosen)
    {
        foreach (var option in SourceOptions)
            if (option != chosen)
                option.IsChecked = false;
        _curveSource = chosen.Value;
        if (_curveSource == FanTempSource.Sensor && _curveSensorId is null)
            _curveSensorId = SensorChoices.FirstOrDefault()?.Id;
        OnPropertyChanged(nameof(ShowSensorPicker));
        OnPropertyChanged(nameof(SelectedSensor));
        OnPropertyChanged(nameof(CurveSourceText));
        UpdateCurveTemperature();
        if (_updatingCurve || _curveBuiltIn)
            return;
        _lastCurveEdit = DateTime.UtcNow;
        SaveSelectedCurve();
    }

    private void SaveSelectedCurve()
    {
        if (SelectedCurve is not { BuiltIn: false } curve || _curvePoints is null)
            return;
        var changed = curve with { Name = FanCurves.CleanName(_curveName), Source = _curveSource, Points = _curvePoints,
            Rise = _curveRise, Fall = _curveFall, Margin = _curveMargin, SensorId = _curveSensorId, MixIds = _curveMixIds,
        };
        _ = SaveCurveAsync(changed);
    }

    private async Task SaveCurveAsync(FanCurveDef curve)
    {
        var result = await FanClient.SaveCurveAsync(curve);
        Error = result.Error;
        if (result.Status is not null)
        {
            // Lo que acaba de escribir el usuario manda sobre la respuesta durante unos segundos.
            ApplyStatus(result.Status);
        }
        else
        {
            // No se ha aceptado: se vuelve a enseñar lo que hay guardado.
            _lastCurveEdit = DateTime.MinValue;
            ShowSelectedCurve(force: true);
        }
    }

    private async Task CreateCurveAsync(FanCurveDef curve)
    {
        _idsBeforeCreate = Curves.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        Apply(await FanClient.SaveCurveAsync(curve));
    }

    /// <summary>Vuelve la curva borrada y se queda elegida.</summary>
    private async Task RestoreCurveAsync(string id)
    {
        _idsBeforeCreate = Curves.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _lastActiveEdit = DateTime.MinValue; // si era el modo general, se enseña ya
        var result = await FanClient.RestoreCurveAsync(id);
        if (result.Error is not null)
            _idsBeforeCreate = null;
        Apply(result);
    }

    private string NextName(string baseName)
    {
        var names = Curves.Select(c => c.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!names.Contains(baseName) && baseName != "Curva")
            return baseName;
        for (int i = 1; ; i++)
            if (!names.Contains($"{baseName} {i}"))
                return $"{baseName} {i}";
    }

    /// <summary>Muestra la curva elegida, salvo si el usuario la está editando.</summary>
    private void ShowSelectedCurve(bool force = false)
    {
        if (SelectedCurve is not { } curve)
            return;
        bool editingRecently = DateTime.UtcNow - _lastCurveEdit < EditHold || _nameDebounce.IsEnabled;
        if (force || !editingRecently)
        {
            _updatingCurve = true;
            try
            {
                _curveBuiltIn = curve.BuiltIn;
                OnPropertyChanged(nameof(CurveIsEditable));
                OnPropertyChanged(nameof(CurveHint));
                OnPropertyChanged(nameof(CurveDescription));
                CurveName = curve.Name;
                CurvePoints = curve.Points;
                _curveSource = curve.Source;
                LoadResponse(curve);
                foreach (var option in SourceOptions)
                    option.IsChecked = option.Value == curve.Source;
                OnPropertyChanged(nameof(CurveSourceText));
            }
            finally
            {
                _updatingCurve = false;
            }
        }
        UpdateCurveTemperature();
    }

    /// <summary>La raya de la gráfica: la temperatura a la que reacciona la curva ahora mismo.</summary>
    private void UpdateCurveTemperature()
    {
        float? cpu = _status?.CpuTemperature, gpu = _status?.GpuTemperature;
        if (CurveIsMix)
        {
            CurveTemperature = null;
            CurveTemperatureText = "";
            UpdateMix();
            return;
        }
        if (_curveSource is FanTempSource.Disk or FanTempSource.Sensor)
        {
            var probe = new FanCurveDef("", "", _curveSource, [], SensorId: _curveSensorId);
            CurveTemperature = _temperatures.For(probe, isGpuFan: false, out bool fallback);
            CurveTemperatureText = CurveTemperature is null ? "Esperando la temperatura…"
                : fallback ? $"No llega esa temperatura: mientras tanto se usa la más alta entre CPU y GPU ({CurveTemperature:0} °C)."
                : $"La raya marca la temperatura de ahora ({CurveTemperature:0} °C).";
            UpdateSimulation();
            return;
        }
        CurveTemperature = FanCurves.Temperature(_curveSource, isGpuFan: false, cpu, gpu);
        CurveTemperatureText = _curveSource == FanTempSource.Auto && gpu is { } g
            ? $"La raya marca la más alta entre CPU y GPU ({CurveTemperature:0} °C), que siguen los ventiladores de la placa. Los de la gráfica siguen la GPU ({g:0} °C)."
            : "";
        UpdateSimulation();
    }

    /// <summary>Rehace las listas de curvas solo si cambian (para no perder la selección cada segundo).</summary>
    private void RefreshLibrary()
    {
        var curves = Curves;
        string key = string.Join('|', curves.Select(c =>
            $"{c.Id}:{c.Name}:{c.Source}:{c.Rise}:{c.Fall}:{c.Margin}:{c.SensorId}:{string.Join('+', c.MixIds ?? [])}:{string.Join(',', c.Points.Select(p => $"{p.Temp:0.#}/{p.Duty:0.#}"))}"));
        if (key != _libraryKey)
        {
            _libraryKey = key;
            string? previous = _selectedCurveId;

            // Recién creada: se selecciona para editarla.
            if (_idsBeforeCreate is not null && curves.FirstOrDefault(c => !_idsBeforeCreate.Contains(c.Id)) is { } created)
            {
                _selectedCurveId = created.Id;
                _idsBeforeCreate = null;
            }
            if (SelectedCurve is null)
                _selectedCurveId = "balanced";

            _updatingCurve = true;
            BuiltInOptions = curves.Where(c => c.BuiltIn).Select(c => new ChoiceOption<string>(c.Name, c.Id, OnCurveChosen)).ToArray();
            UserOptions = curves.Where(c => !c.BuiltIn).Select(c => new ChoiceOption<string>(c.Name, c.Id, OnCurveChosen)).ToArray();
            foreach (var option in CurveOptions)
                option.IsChecked = option.Value == _selectedCurveId;
            _updatingCurve = false;
            // Solo se fuerza si cambia la curva elegida: si el usuario está escribiendo su nombre, no se le pisa.
            ShowSelectedCurve(force: previous != _selectedCurveId || _curvePoints is null);

            RebuildMixChoices();

            _updatingActive = true;
            ActiveBuiltIn = curves.Where(c => c.BuiltIn)
                .Select(c => new CurveChoice(c.Name, c.Id, FanCurves.ShortLabel(c.Id), c.Points, OnActiveChosen))
                .Prepend(new CurveChoice("BIOS", null, FanCurves.ShortLabel(null), null, OnActiveChosen))
                .ToArray();
            ActiveUser = curves.Where(c => !c.BuiltIn)
                .Select(c => new CurveChoice(c.Name, c.Id, FanCurves.LabelOf(c), c.IsMix ? null : c.Points, OnActiveChosen))
                .ToArray();
            // Las fichas nuevas conservan la marca de la que estaba elegida.
            foreach (var option in ActiveOptions)
                option.IsChecked = option.Value == _activeId;
            _activeKey = "";
            _updatingActive = false;
            BuildActiveMenu();
        }
        else
        {
            ShowSelectedCurve();
        }

        // Modo general: lo que diga el servicio, salvo justo después de un clic.
        if (_status is not null && DateTime.UtcNow - _lastActiveEdit >= EditHold)
        {
            string activeKey = _status.ActiveCurveId ?? "";
            if (activeKey != _activeKey)
            {
                _activeKey = activeKey;
                _updatingActive = true;
                foreach (var option in ActiveOptions)
                    option.IsChecked = option.Value == _status.ActiveCurveId;
                _activeId = _status.ActiveCurveId;
                _updatingActive = false;
                NotifyActiveMenu();
            }
        }
        UpdateActiveDescription();
    }

    /// <summary>Opciones del desplegable de cada ventilador, por apartados.</summary>
    private IReadOnlyList<FollowOption> BuildFollowOptions()
    {
        string active = Curves.FirstOrDefault(c => c.Id == _status?.ActiveCurveId)?.Name ?? "BIOS";
        var options = new List<FollowOption> { new(FanMode.Auto, null, $"Modo general ({active})") };

        options.Add(FollowOption.Header("DE SERIE"));
        options.AddRange(Curves.Where(c => c.BuiltIn).Select(c => new FollowOption(FanMode.Curve, c.Id, c.Name, Indented: true)));

        var own = Curves.Where(c => !c.BuiltIn).ToArray();
        if (own.Length > 0)
        {
            options.Add(FollowOption.Header("TUS CURVAS"));
            options.AddRange(own.Select(c => new FollowOption(FanMode.Curve, c.Id, c.Name, Indented: true)));
        }

        options.Add(FollowOption.Header("OTROS"));
        options.Add(new FollowOption(FanMode.Manual, null, "Manual (porcentaje fijo)", Indented: true));
        options.Add(new FollowOption(FanMode.Bios, null, "BIOS", Indented: true));
        return options;
    }
}
