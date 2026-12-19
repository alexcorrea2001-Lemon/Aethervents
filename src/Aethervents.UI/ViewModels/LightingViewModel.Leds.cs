using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.ViewModels;

/// <summary>I6: un LED del dispositivo abierto en el panel (un cuadro de la fila).</summary>
public sealed class LightingLedCell(int index, string name) : ObservableObject
{
    private bool _isSelected;
    private bool _hasOwn;
    private Brush _colorBrush = Brushes.Transparent;

    public int Index { get; } = index;
    public string Name { get; } = name;
    public string Number => (Index + 1).ToString();

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public bool HasOwn { get => _hasOwn; set { if (Set(ref _hasOwn, value)) OnPropertyChanged(nameof(ToolTip)); } }
    public Brush ColorBrush { get => _colorBrush; set => Set(ref _colorBrush, value); }
    public string ToolTip => HasOwn ? $"{Name} · color propio" : Name;
}

// Iluminación: color propio de cada LED del dispositivo abierto (I6).
public sealed partial class LightingViewModel
{
    private string _ledKey = "";
    private string _ledColorHex = "#EF4444";

    public ObservableCollection<LightingLedCell> LedCells { get; } = [];

    /// <summary>El apartado sale con dos o más LED y cuando no se está editando una zona.</summary>
    public bool HasLedSection => LedCells.Count >= 2 && !IsEditingZone;

    /// <summary>Con Arcoíris, un efecto del dispositivo o «Apagada», los LED propios se guardan pero no se usan.</summary>
    public bool LedsBlocked => _editingDevice is { } row && !LightingLeds.DeviceAllows(_settings.EffectFor(row.Key).Mode);
    public bool LedsUsable => !LedsBlocked;

    public string LedSummary
    {
        get
        {
            int own = LedCells.Count(c => c.HasOwn);
            int selected = LedCells.Count(c => c.IsSelected);
            string ownText = own == 0 ? "Ningún LED con color propio" : own == 1 ? "1 LED con color propio" : $"{own} LED con color propio";
            return selected == 0 ? $"{ownText}. Pulsa uno o varios para elegirlos."
                : $"{ownText} · {(selected == 1 ? "1 elegido" : $"{selected} elegidos")}.";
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
    public RelayCommand ClearLedsCommand => _clearLeds ??= new RelayCommand(_ => ClearLeds(), _ => LedCells.Any(c => c.IsSelected && c.HasOwn));
    public RelayCommand ClearAllLedsCommand => _clearAllLeds ??= new RelayCommand(_ => ClearLeds(all: true), _ => LedCells.Any(c => c.HasOwn));
    private RelayCommand? _selectAllLeds, _selectNoLeds, _paintLeds, _clearLeds, _clearAllLeds;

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

    private void ClearLeds(bool all = false)
    {
        if (_editingDevice is not { } row || !_settings.Custom.TryGetValue(row.Key, out var effect) || effect.Leds is null)
            return;
        foreach (var cell in LedCells.Where(c => all || c.IsSelected))
            effect.Leds.Remove(cell.Index);
        if (effect.Leds.Count == 0)
            effect.Leds = null;
        RefreshLedCells();
        Edited(immediate: true);
    }

    private void ResetLeds()
    {
        _ledKey = "";
        _lastSelectedCount = 0;
    }

    /// <summary>Rehace los cuadros si cambia el dispositivo o su número de LED; si no, solo los colores.</summary>
    private void RebuildLedCells()
    {
        var row = _editingDevice;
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

    /// <summary>Color de cada cuadro: el propio, el de su zona o el del dispositivo.</summary>
    private void RefreshLedCells()
    {
        if (_editingDevice is { } row)
        {
            var effect = _settings.EffectFor(row.Key);
            var zoneColor = new string?[row.LedCount];
            int at = 0;
            foreach (var zone in row.ZoneInfos)
                for (int i = 0; i < zone.Leds && at < zoneColor.Length; i++)
                    zoneColor[at++] = zone.CurrentColor;
            foreach (var cell in LedCells)
            {
                string? own = effect.Leds?.GetValueOrDefault(cell.Index);
                cell.HasOwn = own is not null;
                string? hex = own ?? (cell.Index < zoneColor.Length ? zoneColor[cell.Index] : null);
                cell.ColorBrush = hex is not null ? LightingEffectEditor.ToBrush(hex) : row.ColorBrush;
            }
        }
        foreach (var name in new[] { nameof(HasLedSection), nameof(LedsBlocked), nameof(LedsUsable), nameof(LedSummary) })
            OnPropertyChanged(name);
        CommandManager.InvalidateRequerySuggested();
    }

    private int _lastSelectedCount;

    private void LedSelectionChanged()
    {
        // Al empezar a elegir, el color para pintar toma el que ya lleva el primer LED elegido.
        int selected = LedCells.Count(c => c.IsSelected);
        if (_lastSelectedCount == 0 && selected > 0 && LedCells.First(c => c.IsSelected).ColorBrush is SolidColorBrush { } brush)
            LedColorHex = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
        _lastSelectedCount = selected;
        OnPropertyChanged(nameof(LedSummary));
        CommandManager.InvalidateRequerySuggested();
    }
}
