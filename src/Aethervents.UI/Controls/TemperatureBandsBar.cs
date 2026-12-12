using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.Controls;

/// <summary>
/// Barra de 20 a 110 °C con el color de cada tramo del modo Temperatura, sus límites y una marca en la
/// temperatura actual. Con el paso suave se dibuja con la misma mezcla que usa el servicio.
/// </summary>
public sealed class TemperatureBandsBar : FrameworkElement
{
    private const double MinTemp = LightingSettings.MinBandTemp, MaxTemp = LightingSettings.MaxBandTemp;

    public static readonly DependencyProperty BandsProperty = DependencyProperty.Register(
        nameof(Bands), typeof(IReadOnlyList<TemperatureBand>), typeof(TemperatureBandsBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TemperatureProperty = DependencyProperty.Register(
        nameof(Temperature), typeof(double), typeof(TemperatureBandsBar),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SmoothProperty = DependencyProperty.Register(
        nameof(Smooth), typeof(bool), typeof(TemperatureBandsBar),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground), typeof(Brush), typeof(TemperatureBandsBar),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<TemperatureBand>? Bands
    {
        get => (IReadOnlyList<TemperatureBand>?)GetValue(BandsProperty);
        set => SetValue(BandsProperty, value);
    }

    /// <summary>Temperatura actual; NaN para no dibujar la marca.</summary>
    public double Temperature { get => (double)GetValue(TemperatureProperty); set => SetValue(TemperatureProperty, value); }
    public bool Smooth { get => (bool)GetValue(SmoothProperty); set => SetValue(SmoothProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, 62);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        if (w < 20 || Bands is not { Count: > 0 } bands)
            return;
        const double barTop = 24, barHeight = 14;
        double X(double t) => (Math.Clamp(t, MinTemp, MaxTemp) - MinTemp) / (MaxTemp - MinTemp) * w;

        // La barra: una columna de 2 px por paso, con el color que daría el servicio.
        var clip = new RectangleGeometry(new Rect(0, barTop, w, barHeight), 4, 4);
        clip.Freeze();
        dc.PushClip(clip);
        for (double x = 0; x < w; x += 2)
        {
            float t = (float)(MinTemp + x / w * (MaxTemp - MinTemp));
            var c = LightingEffects.ForTemperature(bands, t, Smooth);
            var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            brush.Freeze();
            dc.DrawRectangle(brush, null, new Rect(x, barTop, 2.5, barHeight));
        }
        dc.Pop();

        // Límites con su temperatura debajo.
        var typeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var band in bands)
        {
            if (band.UpTo is not { } limit)
                continue;
            double x = X(limit);
            var pen = new Pen(Foreground, 1);
            pen.Freeze();
            dc.DrawLine(pen, new Point(x, barTop + barHeight), new Point(x, barTop + barHeight + 4));
            var text = new FormattedText($"{limit:0} °C", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, 11, Foreground, dpi);
            dc.DrawText(text, new Point(Math.Clamp(x - text.Width / 2, 0, w - text.Width), barTop + barHeight + 5));
        }

        // Marca de la temperatura actual: un triángulo encima de la barra, con los grados en una etiqueta.
        if (!double.IsNaN(Temperature))
        {
            double x = X(Temperature);
            var bold = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var label = new FormattedText($"{Temperature:0} °C", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold, 11.5, Brushes.White, dpi);
            double pillWidth = label.Width + 12;
            double pillLeft = Math.Clamp(x - pillWidth / 2, 0, Math.Max(0, w - pillWidth));
            var pillBrush = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x15, 0x1A));
            pillBrush.Freeze();
            dc.DrawRoundedRectangle(pillBrush, null, new Rect(pillLeft, 0, pillWidth, 16), 8, 8);
            dc.DrawText(label, new Point(pillLeft + 6, 8 - label.Height / 2));

            var tri = new StreamGeometry();
            using (var ctx = tri.Open())
            {
                ctx.BeginFigure(new Point(x - 5, 17), true, true);
                ctx.LineTo(new Point(x + 5, 17), true, false);
                ctx.LineTo(new Point(x, barTop - 1), true, false);
            }
            tri.Freeze();
            dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 0.5), tri);
            var line = new Pen(Brushes.White, 2);
            line.Freeze();
            dc.DrawLine(line, new Point(x, barTop), new Point(x, barTop + barHeight));
        }
    }
}
