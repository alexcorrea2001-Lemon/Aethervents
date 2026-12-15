using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;

namespace Aethervents.UI.Controls;

/// <summary>Una serie de la gráfica: valores del más antiguo al más reciente; null es un hueco.</summary>
public sealed record ChartSeries(float?[] Values, Brush Stroke, string? Label = null);

/// <summary>
/// Gráfica de líneas ligera, dibujada a mano: sin librerías externas ni miles de elementos visuales.
/// El eje Y se ajusta a los datos; las líneas guía muestran tres valores de referencia.
/// </summary>
public sealed class LineChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
        nameof(Series), typeof(IReadOnlyList<ChartSeries>), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(LineChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowAxisProperty = DependencyProperty.Register(
        nameof(ShowAxis), typeof(bool), typeof(LineChart),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Amplitud mínima del eje Y, para que una temperatura estable no parezca una montaña.</summary>
    public static readonly DependencyProperty MinSpanProperty = DependencyProperty.Register(
        nameof(MinSpan), typeof(double), typeof(LineChart),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartSeries>? Series
    {
        get => (IReadOnlyList<ChartSeries>?)GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public bool ShowAxis
    {
        get => (bool)GetValue(ShowAxisProperty);
        set => SetValue(ShowAxisProperty, value);
    }

    public double MinSpan
    {
        get => (double)GetValue(MinSpanProperty);
        set => SetValue(MinSpanProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width < 20 || height < 20)
            return;

        // Fondo transparente para recibir el ratón en toda el área.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));

        var series = Series;
        if (series is null || series.Count == 0 || !TryRange(series, out double dataMin, out double dataMax, out bool nonNegative))
        {
            DrawCentered(dc, "Esperando datos...", width, height);
            return;
        }

        // Eje con marcas redondas (múltiplos de 1, 2, 5 o 10) que cubren todos los datos.
        var scale = ChartScale.Nice(dataMin, dataMax, MinSpan, nonNegative);
        double min = scale.Min, max = scale.Max;

        var gridBrush = (Brush)FindResource("Brush.Border");
        var textBrush = (Brush)FindResource("Brush.TextSecondary");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double left = ShowAxis ? 52 : 0;
        const double top = 8, bottom = 8;
        double plotW = width - left, plotH = height - top - bottom;

        var gridPen = new Pen(gridBrush, 1) { DashStyle = DashStyles.Dash };
        gridPen.Freeze();
        foreach (double tick in scale.Ticks())
        {
            double y = Math.Round(top + plotH * (1 - (tick - min) / (max - min))) + 0.5;
            dc.DrawLine(gridPen, new Point(left, y), new Point(width, y));
            if (ShowAxis)
            {
                var text = new FormattedText($"{tick.ToString("0.#", CultureInfo.CurrentCulture)}{Unit}",
                    CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, textBrush, dpi);
                dc.DrawText(text, new Point(left - text.Width - 8, y - text.Height / 2));
            }
        }

        foreach (var s in series)
            DrawSeries(dc, s, left, top, plotW, plotH, min, max);
    }

    private static void DrawSeries(DrawingContext dc, ChartSeries s, double left, double top,
        double plotW, double plotH, double min, double max)
    {
        int n = s.Values.Length;
        if (n == 0)
            return;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            bool drawing = false;
            for (int i = 0; i < n; i++)
            {
                if (s.Values[i] is not { } v)
                {
                    drawing = false;
                    continue;
                }
                double x = left + (n == 1 ? plotW : plotW * i / (n - 1));
                double y = top + plotH * (1 - (v - min) / (max - min));
                if (!drawing)
                {
                    ctx.BeginFigure(new Point(x, y), false, false);
                    drawing = true;
                }
                else
                {
                    ctx.LineTo(new Point(x, y), true, true);
                }
            }
        }
        geometry.Freeze();

        // Relleno bajo la línea, de su color a transparente (cada tramo con datos por separado).
        if (s.Stroke is SolidColorBrush solid)
        {
            var c = solid.Color;
            var fill = new LinearGradientBrush(Color.FromArgb(0x40, c.R, c.G, c.B), Color.FromArgb(0x02, c.R, c.G, c.B), 90);
            fill.Freeze();
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                Point? first = null, last = null;
                for (int i = 0; i <= n; i++)
                {
                    double? v = i < n ? s.Values[i] : null;
                    if (v is { } value)
                    {
                        var p = new Point(left + (n == 1 ? plotW : plotW * i / (n - 1)), top + plotH * (1 - (value - min) / (max - min)));
                        if (first is null)
                        {
                            ctx.BeginFigure(new Point(p.X, top + plotH), true, true);
                            ctx.LineTo(p, false, false);
                            first = p;
                        }
                        else
                        {
                            ctx.LineTo(p, false, false);
                        }
                        last = p;
                    }
                    else if (first is not null && last is { } end)
                    {
                        ctx.LineTo(new Point(end.X, top + plotH), false, false);
                        first = null;
                        last = null;
                    }
                }
            }
            area.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        var pen = new Pen(s.Stroke, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);

        // Punto en el último valor.
        if (s.Values[n - 1] is { } lastValue)
            dc.DrawEllipse(s.Stroke, null, new Point(left + plotW, top + plotH * (1 - (lastValue - min) / (max - min))), 3.5, 3.5);
    }

    /// <summary>Mínimo y máximo de los datos, y si todos son mayores o iguales que cero.</summary>
    private static bool TryRange(IReadOnlyList<ChartSeries> series, out double min, out double max, out bool nonNegative)
    {
        min = double.MaxValue;
        max = double.MinValue;
        foreach (var s in series)
            foreach (var v in s.Values)
                if (v is { } f)
                {
                    min = Math.Min(min, f);
                    max = Math.Max(max, f);
                }
        nonNegative = min >= 0;
        return min <= max;
    }

    private void DrawCentered(DrawingContext dc, string message, double width, double height)
    {
        var text = new FormattedText(message, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 12, (Brush)FindResource("Brush.TextSecondary"),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point((width - text.Width) / 2, (height - text.Height) / 2));
    }
}
