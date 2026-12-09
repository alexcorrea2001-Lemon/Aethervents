using System.Globalization;
using System.Windows;
using System.Windows.Media;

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
        if (series is null || series.Count == 0 || !TryRange(series, out double min, out double max))
        {
            DrawCentered(dc, "Esperando datos...", width, height);
            return;
        }

        var gridBrush = (Brush)FindResource("Brush.Border");
        var textBrush = (Brush)FindResource("Brush.TextSecondary");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double left = ShowAxis ? 44 : 0;
        const double top = 6, bottom = 6;
        double plotW = width - left, plotH = height - top - bottom;

        var gridPen = new Pen(gridBrush, 1) { DashStyle = DashStyles.Dash };
        gridPen.Freeze();
        for (int i = 0; i <= 2; i++)
        {
            double value = max - (max - min) * i / 2;
            double y = Math.Round(top + plotH * i / 2) + 0.5;
            dc.DrawLine(gridPen, new Point(left, y), new Point(width, y));
            if (ShowAxis)
            {
                var text = new FormattedText($"{value:0}{Unit}", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 11, textBrush, dpi);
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

        var pen = new Pen(s.Stroke, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private bool TryRange(IReadOnlyList<ChartSeries> series, out double min, out double max)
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
        if (min > max)
            return false;

        // Margen y amplitud mínima; los extremos se redondean a múltiplos de 5.
        double span = Math.Max(MinSpan, max - min);
        double mid = (min + max) / 2;
        min = Math.Floor((mid - span * 0.6) / 5) * 5;
        max = Math.Ceiling((mid + span * 0.6) / 5) * 5;
        // Magnitudes que nunca son negativas (RPM, %, °C): el eje empieza en 0 como mínimo,
        // desplazado para conservar la amplitud.
        if (min < 0 && series.All(s => s.Values.All(v => v is null or >= 0)))
        {
            max -= min;
            min = 0;
        }
        if (max <= min)
            max = min + 5;
        return true;
    }

    private void DrawCentered(DrawingContext dc, string message, double width, double height)
    {
        var text = new FormattedText(message, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 12, (Brush)FindResource("Brush.TextSecondary"),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point((width - text.Width) / 2, (height - text.Height) / 2));
    }
}
