using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Fans;

namespace Aethervents.UI.Controls;

/// <summary>
/// Miniatura de una curva de ventilador (20–100 °C, 0–100 %), sin ejes ni textos.
/// Para las fichas del modo general: se ve de un vistazo si una curva es suave o agresiva.
/// Sin puntos dibuja una línea discontinua (la BIOS decide).
/// </summary>
public sealed class MiniCurve : FrameworkElement
{
    private const double MinTemp = 20, MaxTemp = 100;

    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<FanCurvePoint>), typeof(MiniCurve),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(MiniCurve),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <remarks>Es una lista y no un array: el compilador de XAML no admite propiedades de tipo array dentro de plantillas.</remarks>
    public IReadOnlyList<FanCurvePoint>? Points
    {
        get => (IReadOnlyList<FanCurvePoint>?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4)
            return;

        // Fondo transparente para que el ratón cuente en todo el recuadro.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        const double pad = 2;
        double X(double t) => pad + (Math.Clamp(t, MinTemp, MaxTemp) - MinTemp) / (MaxTemp - MinTemp) * (w - 2 * pad);
        double Y(double d) => h - pad - Math.Clamp(d, 0, 100) / 100 * (h - 2 * pad);

        var points = Points;
        if (points is not { Count: > 0 })
        {
            var dashed = new Pen(Stroke, 1.5) { DashStyle = new DashStyle([3, 3], 0) };
            dashed.Freeze();
            dc.DrawLine(dashed, new Point(pad, h / 2), new Point(w - pad, h / 2));
            return;
        }

        // La curva se alarga en horizontal hasta los bordes, como la sigue el servicio.
        var ordered = points.OrderBy(p => p.Temp).ToArray();
        var line = new List<Point> { new(X(MinTemp), Y(ordered[0].Duty)) };
        line.AddRange(ordered.Select(p => new Point(X(p.Temp), Y(p.Duty))));
        line.Add(new Point(X(MaxTemp), Y(ordered[^1].Duty)));

        var area = new StreamGeometry();
        using (var ctx = area.Open())
        {
            ctx.BeginFigure(new Point(line[0].X, h - pad), isFilled: true, isClosed: true);
            ctx.PolyLineTo(line, isStroked: false, isSmoothJoin: true);
            ctx.LineTo(new Point(line[^1].X, h - pad), isStroked: false, isSmoothJoin: false);
        }
        area.Freeze();

        var stroke = new StreamGeometry();
        using (var ctx = stroke.Open())
        {
            ctx.BeginFigure(line[0], isFilled: false, isClosed: false);
            ctx.PolyLineTo(line.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
        }
        stroke.Freeze();

        Brush fill = Stroke.Clone();
        fill.Opacity = 0.18;
        fill.Freeze();
        var pen = new Pen(Stroke, 1.8) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();

        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, pen, stroke);
    }
}
