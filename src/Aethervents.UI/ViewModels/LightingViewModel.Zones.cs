using System.Collections.ObjectModel;
using System.Windows.Media;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.ViewModels;

/// <summary>I5: una zona del dispositivo abierto en el panel.</summary>
public sealed class LightingZoneRow : ObservableObject
{
    private readonly LightingViewModel _owner;
    private bool _hasOwn;
    private bool _isEditing;
    private Brush _colorBrush = Brushes.Transparent;
    private string _modeText = "";

    public LightingZoneRow(LightingViewModel owner, string name, int leds)
    {
        _owner = owner;
        Name = name;
        Leds = leds;
        EditCommand = new RelayCommand(_ => _owner.EditZone(this), _ => _hasOwn);
    }

    public string Name { get; }
    public int Leds { get; }
    public string LedText => Leds == 1 ? "1 LED" : $"{Leds} LED";
    public RelayCommand EditCommand { get; }

    /// <summary>Tiene su propio modo (si no, sigue al dispositivo).</summary>
    public bool HasOwn
    {
        get => _hasOwn;
        set
        {
            if (Set(ref _hasOwn, value))
                _owner.SetZoneOwn(this, value);
        }
    }

    /// <summary>Es la zona que está ahora en el editor.</summary>
    public bool IsEditing { get => _isEditing; set => Set(ref _isEditing, value); }

    public Brush ColorBrush { get => _colorBrush; set => Set(ref _colorBrush, value); }
    public string ModeText { get => _modeText; set => Set(ref _modeText, value); }

    /// <summary>Cambio desde el servicio, sin avisar al panel.</summary>
    public void SetOwnQuietly(bool own)
    {
        if (_hasOwn == own)
            return;
        _hasOwn = own;
        OnPropertyChanged(nameof(HasOwn));
    }
}

// Iluminación: zonas del dispositivo abierto en el panel (I5).
public sealed partial class LightingViewModel
{
    private string? _editingZone;
    private bool _zonesExpanded;
    private string _zoneNamesKey = "";

    public ObservableCollection<LightingZoneRow> Zones { get; } = [];

    /// <summary>El apartado «Zonas» sale si el dispositivo tiene al menos dos zonas con LED.</summary>
    public bool HasZoneSection => _allZones.Count >= 2;

    private IReadOnlyList<LightingZoneInfo> _allZones = [];

    /// <summary>Hay al menos dos zonas con LED: se pueden repartir colores.</summary>
    public bool CanSplitZones => LightingZones.CanSplit(_allZones);

    /// <summary>Por qué no se pueden repartir (por ejemplo, solo una zona tiene LED).</summary>
    public string ZoneExplanation => LightingZones.Explain(_allZones);
    public bool HasZoneExplanation => ZoneExplanation.Length > 0;

    /// <summary>Zonas con 0 LED (tiras sin tamaño en OpenRGB): no se muestran, solo se avisa.</summary>
    public string? EmptyZonesText { get; private set; }
    public bool HasEmptyZones => EmptyZonesText is not null;

    /// <summary>«Igual en todas las zonas»: ninguna zona con modo propio. Al encenderlo se quitan las que hubiera.</summary>
    public bool SameInAllZones
    {
        get => !_zonesExpanded && !DeviceHasOwnZones();
        set
        {
            if (value == SameInAllZones)
                return;
            if (value)
            {
                _zonesExpanded = false;
                BackToDevice();
                if (_editingDevice is { } row && _settings.Custom.TryGetValue(row.Key, out var effect) && effect.Zones is not null)
                {
                    effect.Zones = null;
                    Edited(immediate: true);
                }
                foreach (var zone in Zones)
                    zone.SetOwnQuietly(false);
            }
            else
            {
                _zonesExpanded = true;
            }
            RefreshZoneRows();
        }
    }

    public bool ShowZoneList => CanSplitZones && !SameInAllZones;

    /// <summary>Con Arcoíris o un efecto del dispositivo las zonas no se usan.</summary>
    public bool ZonesBlocked => _editingDevice is { } row && !LightingZones.DeviceAllowsZones(_settings.EffectFor(row.Key).Mode);

    public bool ZonesUsable => !ZonesBlocked;

    public bool IsEditingZone => _editingZone is not null;
    public string EditingZoneText => _editingZone is { } zone ? $"Editando la zona «{zone}»" : "";
    public RelayCommand BackToDeviceCommand => _backToDevice ??= new RelayCommand(_ => BackToDevice());
    private RelayCommand? _backToDevice;

    /// <summary>Una zona pasa a tener su propio modo (empieza como el dispositivo) o vuelve a seguirlo.</summary>
    public void SetZoneOwn(LightingZoneRow zone, bool own)
    {
        if (_editingDevice is not { } row)
            return;
        _settings.Customize(row.Key);
        var device = _settings.Custom[row.Key];
        if (own)
        {
            (device.Zones ??= new(StringComparer.Ordinal))[zone.Name] = LightingZones.StartFrom(device);
            _zonesExpanded = true;
            EditZone(zone);
        }
        else
        {
            device.Zones?.Remove(zone.Name);
            if (device.Zones is { Count: 0 })
                device.Zones = null;
            if (_editingZone == zone.Name)
                BackToDevice();
        }
        RefreshZoneRows();
        Edited(immediate: true);
    }

    /// <summary>Lleva la zona al editor (el mismo del dispositivo, con los modos de zona).</summary>
    public void EditZone(LightingZoneRow zone)
    {
        if (_editingDevice is not { } row || _settings.EffectFor(row.Key).Zones?.ContainsKey(zone.Name) != true)
            return;
        _editingZone = zone.Name;
        LoadEditor();
        UpdateEditorTemperatures();
        RefreshZoneRows();
    }

    private void BackToDevice()
    {
        if (_editingZone is null)
            return;
        _editingZone = null;
        LoadEditor();
        UpdateEditorTemperatures();
        RefreshZoneRows();
    }

    /// <summary>Al cambiar de dispositivo: se vuelve a editar el dispositivo entero.</summary>
    private void ResetZones()
    {
        _editingZone = null;
        _zonesExpanded = false;
        _zoneNamesKey = "";
        DeviceEditor.ZoneOnly = false;
    }

    /// <summary>Lo que hay en el editor: la zona elegida o el dispositivo.</summary>
    private LightingEffect EditedEffect()
    {
        if (_editingDevice is not { } row)
            return _settings.General;
        var device = _settings.EffectFor(row.Key);
        return _editingZone is { } zone && device.Zones?.TryGetValue(zone, out var own) == true && own is not null ? own : device;
    }

    private void LoadEditor()
    {
        if (_editingDevice is not { } row)
            return;
        // Si la zona ya no tiene modo propio (o no existe), se vuelve al dispositivo.
        if (_editingZone is { } zone && _settings.EffectFor(row.Key).Zones?.ContainsKey(zone) != true)
            _editingZone = null;
        DeviceEditor.ZoneOnly = _editingZone is not null;
        DeviceEditor.Load(EditedEffect());
    }

    /// <summary>Rehace la lista de zonas si el dispositivo abierto ha cambiado de zonas; si no, solo los colores.</summary>
    private void RebuildZoneRows()
    {
        var infos = _editingDevice?.ZoneInfos ?? [];
        _allZones = infos;
        var usable = infos.Where(z => z.Leds > 0).GroupBy(z => z.Name).Select(g => g.First()).ToArray();
        string key = (_editingDevice?.Key ?? "") + "|" + string.Join('|', usable.Select(z => $"{z.Name}:{z.Leds}"));
        if (key != _zoneNamesKey)
        {
            _zoneNamesKey = key;
            Zones.Clear();
            foreach (var info in usable)
                Zones.Add(new LightingZoneRow(this, info.Name, info.Leds));
            int empty = infos.Count(z => z.Leds == 0);
            EmptyZonesText = empty == 0 ? null
                : !LightingZones.CanSplit(infos) ? null // ya lo explica ZoneExplanation
            : empty == 1 ? "Hay 1 zona sin tamaño (0 LED). Si tiene una tira conectada, dale su número de LED en OpenRGB (Zonas → Resize)."
                : $"Hay {empty} zonas sin tamaño (0 LED). Si tienen tiras conectadas, dales su número de LED en OpenRGB (Zonas → Resize).";
            OnPropertyChanged(nameof(HasZoneSection));
            OnPropertyChanged(nameof(CanSplitZones));
            OnPropertyChanged(nameof(ZoneExplanation));
            OnPropertyChanged(nameof(HasZoneExplanation));
            OnPropertyChanged(nameof(EmptyZonesText));
            OnPropertyChanged(nameof(HasEmptyZones));
        }
        foreach (var zone in Zones)
            if (infos.FirstOrDefault(z => z.Name == zone.Name)?.CurrentColor is { } hex)
                zone.ColorBrush = LightingEffectEditor.ToBrush(hex);
        RefreshZoneRows();
    }

    /// <summary>Marca qué zonas tienen modo propio, cuál se edita y el texto de cada una.</summary>
    private void RefreshZoneRows()
    {
        var device = _editingDevice is { } row ? _settings.EffectFor(row.Key) : null;
        foreach (var zone in Zones)
        {
            var own = device?.Zones?.GetValueOrDefault(zone.Name);
            zone.SetOwnQuietly(own is not null);
            zone.IsEditing = zone.Name == _editingZone;
            zone.ModeText = own is null ? "Como el dispositivo" : LightingEffects.ModeName(own.Mode);
        }
        foreach (var name in new[]
                 {
                     nameof(SameInAllZones), nameof(ShowZoneList), nameof(ZonesBlocked), nameof(ZonesUsable), nameof(IsEditingZone), nameof(EditingZoneText), nameof(HasLedSection),
                 })
            OnPropertyChanged(name);
    }

    private bool DeviceHasOwnZones() =>
        _editingDevice is { } row && LightingZones.HasZones(_settings.EffectFor(row.Key));
}
