using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Una gráfica de la zona de abajo: los sensores seleccionados que se miden en la misma unidad.</summary>
/// <param name="SpanSeconds">Tiempo que cubre la gráfica, para decir «hace 2 min» al pasar el ratón.</param>
public sealed record ChartGroup(string Title, string Unit, IReadOnlyList<ChartSeries> Series, IReadOnlyList<SensorRowViewModel> Rows, double Height,
    double SpanSeconds = 0);

/// <summary>Apartado de una lista de sensores: un tipo (Temperaturas, Uso...) o un componente.</summary>
public sealed class SensorSectionViewModel(string title) : ObservableObject
{
    private bool _isVisible = true;

    public string Title { get; } = title;
    public List<SensorRowViewModel> Rows { get; } = [];
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    public void RefreshVisibility() => IsVisible = Rows.Any(r => r.IsVisible);
}

/// <summary>Un componente (CPU, gráfica, placa...): sus sensores, por tipo.</summary>
public sealed class HardwareGroupViewModel(string name, string kindText, string glyph, HardwareKind kind) : ObservableObject
{
    private bool _isVisible = true;
    private bool _isSelected;
    private string _countText = "";

    public string Name { get; } = name;
    public string KindText { get; } = kindText;
    public string Glyph { get; } = glyph;
    public HardwareKind Kind { get; } = kind;
    public ObservableCollection<SensorRowViewModel> Rows { get; } = [];
    public List<SensorSectionViewModel> Sections { get; } = [];
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    /// <summary>Elegido en la lista de la izquierda del Detalle.</summary>
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public string CountText { get => _countText; set => Set(ref _countText, value); }
}

/// <summary>Columna del Resumen: uno o varios componentes, con sus sensores por apartados.</summary>
public sealed class SummaryColumnViewModel(string title, string model, HardwareGroupViewModel? detail) : ObservableObject
{
    private bool _isVisible = true;

    public string Title { get; } = title;
    public string Model { get; } = model;

    /// <summary>Componente que se abre en el Detalle al pulsar el título.</summary>
    public HardwareGroupViewModel? Detail { get; } = detail;
    public List<SensorSectionViewModel> Sections { get; } = [];
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }
}
