using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.Controls;

/// <summary>
/// Rueda de color: el tono va alrededor y la saturación del centro (blanco) al borde. Pulsar o arrastrar elige el color
/// (siempre con el valor al máximo: el brillo del efecto se ajusta aparte). <see cref="Hex"/> es «#RRGGBB».
/// </summary>
public sealed class ColorWheel : FrameworkElement
{
    public static readonly DependencyProperty HexProperty = DependencyProperty.Register(
        nameof(Hex), typeof(string), typeof(ColorWheel),
        new FrameworkPropertyMetadata("#FFFFFF",
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    private const int DiscPixels = 256;
    private static BitmapSource? _disc;

    public ColorWheel()
    {
        Cursor = Cursors.Cross;
        Focusable = false;
    }

    public string Hex
    {
        get => (string)GetValue(HexProperty);
        set => SetValue(HexProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
            return;
        double radius = size / 2;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawImage(Disc(), new Rect(center.X - radius, center.Y - radius, size, size));

        // Marca del color elegido, en la posición de su tono y saturación.
        var color = RgbColor.Parse(Hex, RgbColor.Black);
        var (hue, saturation, _) = color.ToHsv();
        double angle = hue * Math.PI / 180;
        var point = new Point(center.X + Math.Cos(angle) * saturation * radius, center.Y - Math.Sin(angle) * saturation * radius);
        var fill = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        fill.Freeze();
        dc.DrawEllipse(fill, new Pen(Brushes.White, 2.5), point, 8, 8);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), 1), point, 10.5, 10.5);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        Pick(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
            Pick(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
            ReleaseMouseCapture();
    }

    private void Pick(Point position)
    {
        double radius = Math.Min(ActualWidth, ActualHeight) / 2;
        if (radius <= 0)
            return;
        double dx = position.X - ActualWidth / 2;
        double dy = ActualHeight / 2 - position.Y; // hacia arriba
        double saturation = Math.Min(Math.Sqrt(dx * dx + dy * dy) / radius, 1);
        double hue = Math.Atan2(dy, dx) * 180 / Math.PI;
        SetCurrentValue(HexProperty, RgbColor.FromHsv(hue, saturation, 1).ToHex());
    }

    /// <summary>El disco de colores se dibuja una vez (los píxeles dentro del círculo) y se reutiliza.</summary>
    private static BitmapSource Disc()
    {
        if (_disc is not null)
            return _disc;

        const int n = DiscPixels;
        const double r = n / 2.0;
        var pixels = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                double dx = x + 0.5 - r, dy = r - (y + 0.5);
                double d = Math.Sqrt(dx * dx + dy * dy);
                double alpha = Math.Clamp(r - d, 0, 1); // borde suavizado de un píxel
                if (alpha <= 0)
                    continue;
                var c = RgbColor.FromHsv(Math.Atan2(dy, dx) * 180 / Math.PI, Math.Min(d / r, 1), 1);
                int o = (y * n + x) * 4;
                pixels[o] = (byte)Math.Round(c.B * alpha); // formato premultiplicado: B, G, R, A
                pixels[o + 1] = (byte)Math.Round(c.G * alpha);
                pixels[o + 2] = (byte)Math.Round(c.R * alpha);
                pixels[o + 3] = (byte)Math.Round(255 * alpha);
            }
        }

        var bitmap = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, pixels, n * 4);
        bitmap.Freeze();
        _disc = bitmap;
        return bitmap;
    }
}
