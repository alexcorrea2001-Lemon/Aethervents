using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.ViewModels;
using Aethervents.UI.Views;
using static Aethervents.UI.Tests.WpfHost;

namespace Aethervents.UI.Tests;

public class FanControlViewTests
{
    private static readonly FanCurveDef Low = new("u-baja", "Baja", FanTempSource.Cpu, [new(30, 22), new(55, 30), new(75, 55), new(90, 90)]);
    private static readonly FanCurveDef High = new("u-alta", "Alta", FanTempSource.Gpu, [new(30, 35), new(50, 50), new(70, 80), new(85, 100)]);
    private static readonly FanCurveDef Mix = new("u-mezcla", "Mezcla", FanTempSource.Auto, [new(30, 30), new(80, 100)], MixIds: ["u-baja", "u-alta"]);

    private static FanStatus Status(string? fanCurve, params FanCurveDef[] own) => new(true, null, false, false,
        [new FanChannelInfo("c1", "f1", "AIO", fanCurve is null ? FanMode.Auto : FanMode.Curve, 60, 30, 850, EverSpun: true, CurveId: fanCurve)],
        "silent", [.. FanCurves.BuiltIns, .. own], CpuTemperature: 48, GpuTemperature: 62);

    private static SensorSnapshot Sensors() => new(DateTimeOffset.UtcNow, 2000,
        [new("/cpu", "Intel Core i5-12600KF", HardwareKind.Cpu), new("/gpu", "NVIDIA GeForce RTX 3070", HardwareKind.Gpu)],
        [new("/cpu/t", 0, "CPU Package", SensorKind.Temperature, 48), new("/gpu/t", 1, "GPU Core", SensorKind.Temperature, 62)]);

    private static ComboBox GeneralMode(FanControlView view, FanControlViewModel vm) =>
        Find<ComboBox>(view).Single(c => ReferenceEquals(c.ItemsSource, vm.ActiveMenu));

    private static RadioButton Tab(FanControlView view, string text) => Find<RadioButton>(view).First(r => Equals(r.Content, text));

    private static void Click(RadioButton button)
    {
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(button)).Select();
        Pump();
    }

    /// <summary>Visto por José Alejandro el 22/12/2026: al borrar una curva, el modo general se quedaba sin nada escrito.</summary>
    [Fact]
    public void Al_borrar_una_curva_el_modo_general_sigue_mostrando_su_nombre() => Run(() =>
    {
        var vm = new FanControlViewModel();
        var view = new FanControlView(vm);
        var (window, _) = Open(view);
        vm.ApplyStatus(Status("u-baja", Low, High));
        Pump();
        Click(Tab(view, "Curvas"));

        vm.ApplyStatus(Status(null, High)); // borrada
        Pump();
        Click(Tab(view, "Ventiladores"));
        Capture(window, "modo-general");
        Assert.Equal("Silencioso", (GeneralMode(view, vm).SelectedItem as ActiveMenuItem)?.Label);
        Assert.Equal("Silencioso", (GeneralMode(view, vm).SelectionBoxItem as ActiveMenuItem)?.Label);

        vm.ApplyStatus(Status("u-baja", Low, High)); // deshacer
        Pump();
        Assert.Equal("Silencioso", (GeneralMode(view, vm).SelectedItem as ActiveMenuItem)?.Label);
        window.Close();
    });

    /// <summary>Visto por José Alejandro el 22/12/2026: al entrar en Ventiladores no salía marcada ninguna pestaña.</summary>
    [Fact]
    public void Al_volver_a_entrar_siempre_hay_una_pestaña_marcada() => Run(() =>
    {
        var first = new FanControlView(new FanControlViewModel());
        var (window, content) = Open(first);
        Click(Tab(first, "Curvas"));
        AssertOneTab(first, "Curvas");
        Click(Tab(first, "Ventiladores"));
        AssertOneTab(first, "Ventiladores");
        Click(Tab(first, "Curvas"));

        content.Content = new TextBlock { Text = "Inicio" };
        Pump();
        var second = new FanControlView(new FanControlViewModel());
        content.Content = second;
        Pump();
        AssertOneTab(second, "Ventiladores");

        var third = new FanControlView(new FanControlViewModel());
        content.Content = third;
        Pump();
        AssertOneTab(third, "Ventiladores");
        Click(Tab(third, "Curvas"));
        AssertOneTab(third, "Curvas");

        // Salir y entrar varias veces, dejando marcada una pestaña u otra.
        for (int i = 0; i < 4; i++)
        {
            content.Content = new MonitoringView(new MonitoringViewModel());
            Pump();
            var next = new FanControlView(new FanControlViewModel());
            content.Content = next;
            Pump();
            AssertOneTab(next, "Ventiladores");
            if (i % 2 == 0)
                Click(Tab(next, "Curvas"));
        }
        window.Close();
    });

    [Fact]
    public void En_Monitorizacion_tambien_queda_marcada_una_pestaña_y_un_rango() => Run(() =>
    {
        static string[] Checked(MonitoringView view, params string[] names) =>
            Find<RadioButton>(view).Where(r => r.IsChecked == true && r.Content is string t && names.Contains(t)).Select(r => (string)r.Content).ToArray();

        var (window, content) = Open(new MonitoringView(new MonitoringViewModel()));
        for (int i = 0; i < 2; i++)
        {
            var view = new MonitoringView(new MonitoringViewModel());
            content.Content = view;
            Pump();
            Assert.Single(Checked(view, "Resumen", "Detalle"));
        }
        window.Close();
    });

    [Fact]
    public void Una_mezcla_no_deja_menos_de_dos_ni_mas_de_tres() => Run(() =>
    {
        var vm = new FanControlViewModel();
        vm.ApplyStatus(Status(null, Low, High, Mix));
        vm.UserOptions.Single(o => o.Value == "u-mezcla").IsChecked = true;
        MixChoice Card(string name) => vm.MixChoices.Single(c => c.Name == name);

        Card("Baja").IsChecked = false;
        Assert.True(Card("Baja").IsChecked);
        Assert.True(vm.MixHintIsWarning);

        Card("Silencioso").IsChecked = true;
        Assert.True(Card("Silencioso").IsChecked);
        Assert.Equal("3 de 3 elegidas", vm.MixHint);
        Card("Máximo").IsChecked = true;
        Assert.False(Card("Máximo").IsChecked);
        Assert.True(vm.MixHintIsWarning);
    });

    private static void AssertOneTab(FanControlView view, string expected)
    {
        string[] tabs = ["Ventiladores", "Curvas"];
        Assert.Equal([expected], tabs.Where(t => Tab(view, t).IsChecked == true).ToArray());
    }

    [Fact]
    public void La_mezcla_se_abre_y_enseña_sus_curvas() => Run(() =>
    {
        var vm = new FanControlViewModel();
        var view = new FanControlView(vm);
        var (window, _) = Open(view, height: 1100);
        vm.ApplyStatus(Status(null, Low, High, Mix));
        vm.ShowCurves = true;
        vm.ApplySensors(Sensors());
        vm.UserOptions.Single(o => o.Value == "u-mezcla").IsChecked = true;
        vm.ApplyStatus(Status(null, Low, High, Mix));
        Pump();
        Capture(window, "mezcla");
        Find<ScrollViewer>(view).First().ScrollToEnd();
        Capture(window, "mezcla-abajo");
        UseTheme("Light");
        Capture(window, "mezcla-abajo-claro");
        Find<ScrollViewer>(view).First().ScrollToTop();
        Capture(window, "mezcla-claro");
        UseTheme("Dark");
        Assert.True(vm.CurveIsMix);
        Assert.Equal("68 %", vm.MixResult); // la GPU a 62 °C pide más que la CPU a 48 °C
        Assert.Contains("Alta", vm.MixWinner);
        Assert.Equal(["Baja", "Alta"], vm.MixChoices.Where(c => c.IsChecked).Select(c => c.Name).ToArray());

        vm.UserOptions.Single(o => o.Value == "u-baja").IsChecked = true;
        Pump();
        Capture(window, "curva");
        Assert.False(vm.CurveIsMix);
        window.Close();
    });
}
