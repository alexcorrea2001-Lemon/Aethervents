using Aethervents.Core.Alerts;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

public class AlertSettingsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 14, 30, 0, TimeSpan.Zero);

    private static FanAlertInput Fan(string name, float rpm, float duty = 30, bool pump = false) =>
        new(name, name, rpm, duty, EverSpun: true, IsPump: pump);

    [Fact]
    public void Por_defecto_son_los_umbrales_de_siempre()
    {
        var s = new AlertSettings();
        Assert.Equal(AlertEngine.CpuHot, s.CpuHot);
        Assert.Equal(AlertEngine.GpuHot, s.GpuHot);
        Assert.Equal(AlertEngine.PumpLowRpm, s.PumpLowRpm);
        Assert.True(s.FanStopped);
        Assert.True(s.ServiceDown);
        Assert.NotNull(new UiSettings().Alerts);
    }

    [Fact]
    public void Los_valores_raros_se_corrigen()
    {
        var s = new AlertSettings { CpuHot = 200, GpuHot = float.NaN, PumpLowRpm = 10 };
        s.Normalize();
        Assert.Equal(AlertSettings.MaxCpuHot, s.CpuHot);
        Assert.Equal(AlertEngine.GpuHot, s.GpuHot);
        Assert.Equal(AlertSettings.MinPumpLowRpm, s.PumpLowRpm);

        var ui = new UiSettings { Alerts = null! };
        ui.Normalize();
        Assert.NotNull(ui.Alerts);
    }

    [Fact]
    public void Avisa_con_el_umbral_elegido()
    {
        var settings = new AlertSettings { CpuHot = 80 };
        var input = new AlertInput(true, 82, 40, []);

        Assert.Empty(new AlertEngine().Check(input, T0));
        Assert.Contains(new AlertEngine().Check(input, T0, settings), a => a.Key == "cpu");
    }

    [Fact]
    public void La_bomba_usa_su_umbral()
    {
        var settings = new AlertSettings { PumpLowRpm = 1500 };
        var engine = new AlertEngine();
        var input = new AlertInput(true, 40, 40, [Fan("Bomba", 1200, pump: true)]);

        engine.Check(input, T0, settings);
        Assert.Contains(engine.Check(input, T0.AddSeconds(10), settings), a => a.Key.StartsWith("pump:"));
    }

    [Fact]
    public void Se_puede_apagar_el_aviso_de_ventilador_parado_y_el_de_servicio()
    {
        var settings = new AlertSettings { FanStopped = false, ServiceDown = false };
        var engine = new AlertEngine();
        var stopped = new AlertInput(true, 40, 40, [Fan("Caja", 0, duty: 60)]);

        engine.Check(stopped, T0, settings);
        Assert.Empty(engine.Check(stopped, T0.AddSeconds(10), settings));
        Assert.Empty(engine.Check(new AlertInput(false, null, null, []), T0.AddSeconds(20), settings));
    }

    [Fact]
    public void El_inicio_usa_los_mismos_umbrales_y_opciones()
    {
        var settings = new AlertSettings { GpuHot = 70, FanStopped = false };
        var input = new AlertInput(true, 40, 72, [Fan("Caja", 0, duty: 60)]);

        var issues = SystemHealth.Check(input, false, false, settings);

        Assert.Single(issues);
        Assert.Contains("gráfica", issues[0].Text);
    }

    [Fact]
    public void La_lista_guarda_los_ultimos_primero_y_no_crece_sin_fin()
    {
        var log = new AlertLog();
        for (int i = 0; i < AlertLog.Max + 5; i++)
            log.Add(new Alert("cpu", $"Aviso {i}", "…"), T0.AddMinutes(i));

        Assert.Equal(AlertLog.Max, log.Entries.Count);
        Assert.Equal($"Aviso {AlertLog.Max + 4}", log.Entries[0].Title);
    }

    [Theory]
    [InlineData(0, "Ahora")]
    [InlineData(5, "Hace 5 min")]
    [InlineData(90, "Hoy, 13:00")]
    [InlineData(60 * 20, "Ayer, 18:30")]
    [InlineData(60 * 24 * 5, "13/12, 14:30")]
    public void Dice_cuando_fue(int minutesAgo, string expected)
    {
        var at = T0.AddMinutes(-minutesAgo);
        Assert.Equal(expected, AlertLog.When(at, T0, TimeSpan.Zero));
    }
}
