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
