using System.Windows;
using System.Windows.Controls;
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
                if (text.ActualWidth is > 0 and < 80)
                    bad.Add($"{screen}: «{text.Text}» en {text.ActualWidth:0} px");
        });
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    });
}
