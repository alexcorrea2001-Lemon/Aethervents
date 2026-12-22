using System.Windows.Controls;
using Aethervents.UI.ViewModels;
using Aethervents.UI.Views;
using static Aethervents.UI.Tests.WpfHost;

namespace Aethervents.UI.Tests;

public class SettingsViewTests
{
    [Fact]
    public void Ajustes_enseña_los_botones_de_la_copia() => Run(() =>
    {
        var view = new SettingsView { DataContext = new SettingsViewModel() };
        var (window, _) = Open(view);
        Capture(window, "ajustes-general");
        foreach (var text in new[] { "Guardar copia", "Recuperar" })
        {
            var button = Find<Button>(view).Single(b => Equals(b.Content, text));
            Assert.True(button.IsVisible);
            Assert.True(button.IsEnabled);
            Assert.NotNull(button.Command);
        }
        window.Close();
    });
}
