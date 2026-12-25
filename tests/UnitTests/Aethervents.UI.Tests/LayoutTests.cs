using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Aethervents.Core.Settings;
using static Aethervents.UI.Tests.WpfHost;

namespace Aethervents.UI.Tests;

/// <summary>M6: tema claro y ventana pequeña.</summary>
public class LayoutTests
{
    [Fact]
    public void Fotos_en_claro_y_en_pequeño() => Run(() =>
    {
        Screens.Visit(900, 660, AppTheme.Light, (window, screen) => Capture(window, "claro-" + screen));
    });

    /// <summary>Con la ventana en su tamaño mínimo, ningún texto se queda en una columna tan estrecha que parta las palabras.</summary>
    [Fact]
    public void En_pequeño_los_textos_tienen_sitio() => Run(() =>
    {
        var bad = new SortedSet<string>(StringComparer.Ordinal);
        Screens.Visit(900, 660, AppTheme.Dark, (window, screen) =>
        {
            foreach (var text in Find<TextBlock>(window).Where(t => t.IsVisible && t.TextWrapping != TextWrapping.NoWrap && t.Text.Length > 14))
                if (text.ActualWidth is > 0 and < 80 && text.ActualHeight > text.FontSize * 2.5)
                    bad.Add($"{screen}: «{text.Text}» en {text.ActualWidth:0} px");
        });
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    });

    /// <summary>Ningún botón, interruptor o barra se sale por un lado (en Ajustes no se podía llegar a ellos).</summary>
    [Fact]
    public void En_pequeño_no_hay_controles_cortados() => Run(() =>
    {
        var bad = new SortedSet<string>(StringComparer.Ordinal);
        Screens.Visit(900, 660, AppTheme.Dark, (window, screen) =>
        {
            foreach (var control in Find<Control>(window).Where(c => c.IsVisible && c.ActualWidth > 0 && c is ButtonBase or ComboBox or Slider or TextBox))
                if (CutOff(control) is { } cut)
                    bad.Add($"{screen}: {AutomationProperties.GetName(control)} {(control as ContentControl)?.Content as string} {cut}");
        });
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    });

    [Fact]
    public void La_comprobacion_ve_un_boton_cortado() => Run(() =>
    {
        var button = new Button { Content = "Ancho", Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        var box = new Grid { Width = 120, Children = { button } };
        var (window, _) = Open(box);
        Assert.NotNull(CutOff(button));
        box.Width = 300;
        Pump();
        Assert.Null(CutOff(button));
        window.Close();
    });

    private static string? CutOff(Control control)
    {
        for (DependencyObject? up = control; up is not null and not Window; up = VisualTreeHelper.GetParent(up))
        {
            if (up is not FrameworkElement parent || LayoutInformation.GetLayoutClip(parent)?.Bounds is not { IsEmpty: false } clip)
                continue;
            var box = control.TransformToAncestor(parent).TransformBounds(new Rect(control.RenderSize));
            if (box.Right > clip.Right + 1 || box.Left < clip.Left - 1)
                return $"se corta {Math.Max(box.Right - clip.Right, clip.Left - box.Left):0} px en {parent.GetType().Name}";
        }
        return null;
    }
}
