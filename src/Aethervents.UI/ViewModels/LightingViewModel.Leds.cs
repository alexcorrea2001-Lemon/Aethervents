using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.ViewModels;

/// <summary>I6: un LED del dispositivo abierto en el panel (un cuadro de la fila).</summary>
public sealed class LightingLedCell(int index, string name) : ObservableObject
{
    private bool _isSelected;
    private bool _isOff = true;
    private Brush _colorBrush = Brushes.Transparent;

    public int Index { get; } = index;
    public string Name { get; } = name;
    public string Number => (Index + 1).ToString();

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public Brush ColorBrush { get => _colorBrush; set => Set(ref _colorBrush, value); }

    /// <summary>Sin pintar: apagado.</summary>
    public bool IsOff { get => _isOff; set { if (Set(ref _isOff, value)) OnPropertyChanged(nameof(ToolTip)); } }
    public string ToolTip => IsOff ? $"{Name} · apagado" : Name;
}

// Iluminación: el modo «Por LED» del dispositivo abierto (I6).
public sealed partial class LightingViewModel
{
    private string _ledKey = "";
    private string _ledColorHex = "#EF4444";

    public ObservableCollection<LightingLedCell> LedCells { get; } = [];

    /// <summary>«Color de cada LED» solo sale con el modo «Por LED» (y editando el dispositivo, no una zona).</summary>
    public bool HasLedSection =>
        LedCells.Count >= 2 && !IsEditingZone && _editingDevice is { } row && _settings.EffectFor(row.Key).Mode == LightingMode.PerLed;

    public string LedSummary
    {
        get
        {
            int selected = LedCells.Count(c => c.IsSelected);
            int off = LedCells.Count(c => c.IsOff);
            string offText = off == 0 ? "" : off == 1 ? " 1 LED apagado." : $" {off} LED apagados.";
            return (selected == 0 ? "Pulsa uno o varios LED para elegirlos." : selected == 1 ? "1 LED elegido." : $"{selected} LED elegidos.") + offText;
        }
    }

    /// <summary>Color con el que se pintan los LED elegidos («#RRGGBB»).</summary>
    public string LedColorHex
    {
        get => _ledColorHex;
        set
        {
            if (Set(ref _ledColorHex, value))
            {
                OnPropertyChanged(nameof(LedColorBrush));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public Brush LedColorBrush => RgbColor.TryParse(_ledColorHex) is { } c ? LightingEffectEditor.ToBrush(c.ToHex()) : Brushes.Transparent;

    public IReadOnlyList<SwatchItem> LedSwatches => _ledSwatches ??= LightingEffectEditor.Presets
        .Select(hex => new SwatchItem(hex, LightingEffectEditor.ToBrush(hex), new RelayCommand(_ => LedColorHex = hex)))
        .ToArray();
    private IReadOnlyList<SwatchItem>? _ledSwatches;

    public RelayCommand SelectAllLedsCommand => _selectAllLeds ??= new RelayCommand(_ => SelectLeds(true));
    public RelayCommand SelectNoLedsCommand => _selectNoLeds ??= new RelayCommand(_ => SelectLeds(false));
    public RelayCommand PaintLedsCommand => _paintLeds ??= new RelayCommand(_ => PaintLeds(),
        _ => RgbColor.TryParse(_ledColorHex) is not null && LedCells.Any(c => c.IsSelected));
    public RelayCommand TurnOffLedsCommand => _turnOffLeds ??= new RelayCommand(_ => TurnOffLeds(), _ => LedCells.Any(c => c.IsSelected && !c.IsOff));
    private RelayCommand? _selectAllLeds, _selectNoLeds, _paintLeds, _turnOffLeds;

    private void SelectLeds(bool selected)
    {
        foreach (var cell in LedCells)
            cell.IsSelected = selected;
        LedSelectionChanged();
    }

    private void PaintLeds()
    {
        if (_editingDevice is not { } row || RgbColor.TryParse(_ledColorHex) is not { } color)
            return;
        _settings.Customize(row.Key);
        var effect = _settings.Custom[row.Key];
        effect.Leds ??= [];
        foreach (var cell in LedCells.Where(c => c.IsSelected))
            effect.Leds[cell.Index] = color.ToHex();
        RefreshLedCells();
        Edited(immediate: true);
    }

    private void TurnOffLeds()
    {
        if (_editingDevice is not { } row || !_settings.Custom.TryGetValue(row.Key, out var effect) || effect.Leds is null)
            return;
        foreach (var cell in LedCells.Where(c => c.IsSelected))
            effect.Leds.Remove(cell.Index);
        if (effect.Leds.Count == 0)
            effect.Leds = null;
        RefreshLedCells();
        Edited(immediate: true);
    }

    /// <summary>
    /// Al pasar a «Por LED»: el color que lleva ahora cada LED (el del dispositivo o el de su zona), para que no cambie nada
    /// hasta que el usuario pinte.
    /// </summary>
    private Dictionary<int, string>? CurrentLedColors()
    {
        var leds = new Dictionary<int, string>();
        foreach (var cell in LedCells)
            if (cell.ColorBrush is SolidColorBrush { Color: var c } && c.A != 0 && (c.R | c.G | c.B) != 0)
                leds[cell.Index] = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        return leds.Count == 0 ? null : leds;
    }

    private void ResetLeds() => _ledKey = "";

    /// <summary>Rehace los cuadros si cambia el dispositivo o su número de LED; si no, solo los colores.</summary>
    private void RebuildLedCells()
    {
        var row = _editingDevice;
        DeviceEditor.SetLedCount(row?.LedCount ?? 0);
        string key = row is null ? "" : $"{row.Key}|{row.LedCount}";
        if (key != _ledKey)
        {
            _ledKey = key;
            LedCells.Clear();
            for (int i = 0; row is not null && i < row.LedCount; i++)
            {
                var cell = new LightingLedCell(i, LightingLeds.Name(row.LedNames, i));
                cell.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(LightingLedCell.IsSelected))
                        LedSelectionChanged();
                };
                LedCells.Add(cell);
            }
        }
        RefreshLedCells();
    }

    /// <summary>
    /// Color de cada cuadro. En «Por LED», el pintado (o apagado). Con otro modo, el que lleva ahora (su zona o el
    /// dispositivo), que es el que se copia al pasar a «Por LED».
    /// </summary>
    private void RefreshLedCells()
    {
        if (_editingDevice is { } row)
        {
            var effect = _settings.EffectFor(row.Key);
            bool perLed = effect.Mode == LightingMode.PerLed;
            var zoneColor = new string?[row.LedCount];
            int at = 0;
            foreach (var zone in row.ZoneInfos)
                for (int i = 0; i < zone.Leds && at < zoneColor.Length; i++)
                    zoneColor[at++] = zone.CurrentColor;
            foreach (var cell in LedCells)
            {
                if (perLed)
                {
                    string? own = effect.Leds?.GetValueOrDefault(cell.Index);
                    cell.IsOff = own is null;
                    cell.ColorBrush = LightingEffectEditor.ToBrush(own ?? "#000000");
                }
                else
                {
                    cell.IsOff = false;
                    string? hex = cell.Index < zoneColor.Length ? zoneColor[cell.Index] : null;
                    cell.ColorBrush = hex is not null ? LightingEffectEditor.ToBrush(hex) : row.ColorBrush;
                }
            }
        }
        RefreshLedProfiles();
        OnPropertyChanged(nameof(HasLedSection));
        OnPropertyChanged(nameof(LedSummary));
        CommandManager.InvalidateRequerySuggested();
    }

    private void LedSelectionChanged()
    {
        OnPropertyChanged(nameof(LedSummary));
        CommandManager.InvalidateRequerySuggested();
    }
}
