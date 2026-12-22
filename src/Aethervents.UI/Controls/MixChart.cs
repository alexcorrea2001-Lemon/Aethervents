using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Controls;

/// <summary>
/// Las curvas de una mezcla en la misma gráfica, cada una con su color y un punto en lo que pide ahora.
/// La que manda va más marcada. Solo se mira: las curvas se cambian en su propia pestaña.
/// </summary>
public sealed class MixChart : FrameworkElement
{
    private const double MinTemp = 20, MaxTemp = 100;
    private const double Left = 46, Right = 14, Top = 12, Bottom = 26;

    public static readonly DependencyProperty LinesProperty = DependencyProperty.Register(
        nameof(Lines), typeof(IReadOnlyList<MixLine>), typeof(MixChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<MixLine>? Lines
    {
        get => (IReadOnlyList<MixLine>?)GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 80 || ActualHeight < 60)
            return;
        var plot = new Rect(Left, Top, ActualWidth - Left - Right, ActualHeight - Top - Bottom);
        Point At(double temp, double duty) => new(
            plot.Left + (Math.Clamp(temp, MinTemp, MaxTemp) - MinTemp) / (MaxTemp - MinTemp) * plot.Width,
            plot.Bottom - Math.Clamp(duty, 0, 100) / 100 * plot.Height);

        var border = (Brush)FindResource("Brush.Border");
        var text = (Brush)FindResource("Brush.TextSecondary");
        var card = (Brush)FindResource("Brush.Card");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var grid = new Pen(border, 1) { DashStyle = DashStyles.Dash };
        grid.Freeze();
        for (int duty = 0; duty <= 100; duty += 25)
        {
            double y = Math.Round(At(MinTemp, duty).Y) + 0.5;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Text($"{duty} %", text, dpi);
            dc.DrawText(label, new Point(plot.Left - 8 - label.Width, y - label.Height / 2));
        }
        for (int temp = (int)MinTemp; temp <= MaxTemp; temp += 20)
        {
            var label = Text($"{temp}°", text, dpi);
            double x = At(temp, 0).X;
            dc.DrawText(label, new Point(Math.Min(x - label.Width / 2, plot.Right - label.Width), plot.Bottom + 7));
        }

        // La que manda se dibuja la última, encima de las demás.
        foreach (var line in (Lines ?? []).OrderBy(l => l.Wins))
        {
            if (line.Points.Count == 0)
                continue;
            var ordered = line.Points.OrderBy(p => p.Temp).ToArray();
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(At(MinTemp, ordered[0].Duty), false, false);
                foreach (var point in ordered)
                    ctx.LineTo(At(point.Temp, point.Duty), true, true);
                ctx.LineTo(At(MaxTemp, ordered[^1].Duty), true, true);
            }
            geometry.Freeze();
            var pen = new Pen(line.Brush, line.Wins ? 3 : 2) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }
        foreach (var line in Lines ?? [])
            if (line is { Temperature: { } temp, Duty: { } duty })
                dc.DrawEllipse(line.Wins ? line.Brush : card, new Pen(line.Brush, 2.5), At(temp, duty), line.Wins ? 7 : 5, line.Wins ? 7 : 5);
    }

    private static FormattedText Text(string value, Brush brush, double dpi) =>
        new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, brush, dpi);
}
