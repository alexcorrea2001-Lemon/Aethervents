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
    public string Description => DashboardLayout.Description(Id);
    public string Glyph => DashboardLayout.Glyph(Id);
    public bool IsFan => DashboardLayout.UsesFanDrawing(Id);
    public bool IsLarge => DashboardLayout.IsLarge(Id);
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
