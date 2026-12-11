using System.Windows;
using System.Windows.Media;

namespace Aethervents.UI.Controls;

/// <summary>
/// Línea pequeña de la evolución de un valor, sin ejes ni textos, con el área de debajo sombreada.
/// La escala se ajusta a los valores (con un margen mínimo para que una lectura estable no parezca un sierra).
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<float?>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinSpanProperty = DependencyProperty.Register(
        nameof(MinSpan), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(bool), typeof(Sparkline),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <remarks>Lista y no array: el compilador de XAML no admite propiedades de tipo array dentro de plantillas.</remarks>
    public IReadOnlyList<float?>? Values
    {
        get => (IReadOnlyList<float?>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>Diferencia mínima entre el punto más alto y el más bajo de la escala.</summary>
    public double MinSpan
    {
        get => (double)GetValue(MinSpanProperty);
        set => SetValue(MinSpanProperty, value);
    }

    public bool Fill
    {
        get => (bool)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Math.Max(0, w), Math.Max(0, h)));
        var values = Values;
        if (values is null || values.Count < 2 || w < 4 || h < 4)
            return;

        var present = values.Where(v => v is not null).Select(v => (double)v!.Value).ToArray();
        if (present.Length < 2)
            return;
        double min = present.Min(), max = present.Max();
        if (max - min < MinSpan)
        {
            double mid = (max + min) / 2;
            min = mid - MinSpan / 2;
            max = mid + MinSpan / 2;
        }

        const double pad = 2;
        double X(int i) => i * (w - 1) / (values.Count - 1);
        double Y(double v) => h - pad - (v - min) / (max - min) * (h - 2 * pad);

        // Tramos continuos: los huecos (null) cortan la línea.
        var stroke = new StreamGeometry();
        var area = new StreamGeometry();
        using (var sctx = stroke.Open())
        using (var actx = area.Open())
        {
            int i = 0;
            while (i < values.Count)
            {
                while (i < values.Count && values[i] is null)
                    i++;
                if (i >= values.Count)
                    break;
                int start = i;
                var points = new List<Point>();
                while (i < values.Count && values[i] is { } v)
                {
                    points.Add(new Point(X(i), Y(v)));
                    i++;
                }
                if (points.Count < 2)
                    continue;
                sctx.BeginFigure(points[0], false, false);
                sctx.PolyLineTo(points.Skip(1).ToList(), true, true);
                actx.BeginFigure(new Point(points[0].X, h), true, true);
                actx.PolyLineTo(points, false, false);
                actx.LineTo(new Point(points[^1].X, h), false, false);
                _ = start;
            }
        }
        stroke.Freeze();
        area.Freeze();

        if (Fill)
        {
            Brush fill = Stroke.Clone();
            fill.Opacity = 0.14;
            fill.Freeze();
            dc.DrawGeometry(fill, null, area);
        }
        var pen = new Pen(Stroke, 1.6) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, stroke);
    }
}
