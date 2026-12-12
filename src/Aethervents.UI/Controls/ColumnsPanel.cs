using System.Windows;
using System.Windows.Controls;

namespace Aethervents.UI.Controls;

/// <summary>
/// Reparte los elementos en N columnas del mismo ancho, poniendo cada uno en la columna más baja.
/// A diferencia de UniformGrid, una tarjeta alta no estira a las demás ni deja huecos debajo.
/// </summary>
public sealed class ColumnsPanel : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(ColumnsPanel),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int columns = Math.Max(1, Columns);
        double width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width / columns;
        var heights = new double[columns];

        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(width, double.PositiveInfinity));
            heights[ShortestColumn(heights)] += child.DesiredSize.Height;
        }

        return new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, heights.Max());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = Math.Max(1, Columns);
        double width = finalSize.Width / columns;
        var heights = new double[columns];

        foreach (UIElement child in InternalChildren)
        {
            int column = ShortestColumn(heights);
            double height = child.DesiredSize.Height;
            child.Arrange(new Rect(column * width, heights[column], width, height));
            heights[column] += height;
        }

        return finalSize;
    }

    private static int ShortestColumn(double[] heights)
    {
        int best = 0;
        for (int i = 1; i < heights.Length; i++)
            if (heights[i] < heights[best])
                best = i;
        return best;
    }
}
