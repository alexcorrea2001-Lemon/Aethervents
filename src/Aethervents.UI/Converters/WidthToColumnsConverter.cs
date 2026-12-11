using System.Globalization;
using System.Windows.Data;

namespace Aethervents.UI.Converters;

/// <summary>Ancho disponible → número de columnas, con un ancho mínimo por columna (parámetro, en píxeles).</summary>
public sealed class WidthToColumnsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double width = value is double w && !double.IsNaN(w) ? w : 0;
        double min = double.TryParse(parameter?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : 320;
        return Math.Clamp((int)(width / min), 1, 6);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
