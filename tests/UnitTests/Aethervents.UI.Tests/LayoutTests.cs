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
}
