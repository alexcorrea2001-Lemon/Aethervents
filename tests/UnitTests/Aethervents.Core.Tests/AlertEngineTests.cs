using Aethervents.Core.Alerts;

namespace Aethervents.Core.Tests;

public class AlertEngineTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(double minutes) => T0.AddMinutes(minutes);

    private static AlertInput Temps(float? cpu, float? gpu = 40, params FanAlertInput[] fans) =>
        new(ServiceUp: true, cpu, gpu, fans);

    [Fact]
    public void Procesador_muy_caliente_avisa_una_vez_y_repite_a_los_10_minutos()
    {
        var engine = new AlertEngine();

        var first = engine.Check(Temps(92), At(0));
        var again = engine.Check(Temps(93), At(1));
        var later = engine.Check(Temps(93), At(11));

        Assert.Single(first);
        Assert.Contains("92", first[0].Message);
        Assert.Empty(again);
        Assert.Single(later);
    }

    [Fact]
    public void El_aviso_de_temperatura_se_rearma_al_bajar_5_grados()
    {
        var engine = new AlertEngine();
        engine.Check(Temps(91), At(0));

        Assert.Empty(engine.Check(Temps(87), At(1)));
        Assert.Empty(engine.Check(Temps(91), At(2)));
        engine.Check(Temps(84), At(3));
        Assert.Single(engine.Check(Temps(91), At(4)));
    }

    [Fact]
    public void Grafica_avisa_desde_85()
    {
        var engine = new AlertEngine();

        Assert.Empty(engine.Check(Temps(50, gpu: 84), At(0)));
        var alerts = engine.Check(Temps(50, gpu: 86), At(1));

        Assert.Single(alerts);
        Assert.Contains("gráfica", alerts[0].Title, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Ventilador_parado_con_potencia_avisa_a_la_segunda_lectura()
    {
        var engine = new AlertEngine();
        var stopped = new FanAlertInput("c1", "Caja", Rpm: 0, Duty: 60, EverSpun: true, IsPump: false);

        Assert.Empty(engine.Check(Temps(50, 40, stopped), At(0)));
        var alerts = engine.Check(Temps(50, 40, stopped), At(0.2));

        Assert.Single(alerts);
        Assert.Contains("Caja", alerts[0].Message);
    }

    [Fact]
    public void No_avisa_de_ventiladores_vacios_lentos_o_sin_potencia()
    {
        var engine = new AlertEngine();
        FanAlertInput[] fans =
        [
            new("c1", "Fan #1", Rpm: 0, Duty: 100, EverSpun: false, IsPump: false),
            new("c2", "Caja", Rpm: 0, Duty: 25, EverSpun: true, IsPump: false),
            new("c3", "Gráfica", Rpm: 0, Duty: 0, EverSpun: true, IsPump: false),
        ];

        engine.Check(Temps(50, 40, fans), At(0));

        Assert.Empty(engine.Check(Temps(50, 40, fans), At(0.2)));
    }

    [Fact]
    public void Bomba_lenta_avisa()
    {
        var engine = new AlertEngine();
        var pump = new FanAlertInput("p", "Fan #6", Rpm: 300, Duty: 27, EverSpun: true, IsPump: true);

        engine.Check(Temps(50, 40, pump), At(0));
        var alerts = engine.Check(Temps(50, 40, pump), At(0.2));

        Assert.Single(alerts);
        Assert.Contains("300", alerts[0].Message);
        Assert.Contains("bomba", alerts[0].Title, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Servicio_detenido_avisa_una_vez_y_otra_si_vuelve_y_cae()
    {
        var engine = new AlertEngine();
        var down = new AlertInput(ServiceUp: false, null, null, []);

        engine.Check(Temps(50), At(0));
        Assert.Single(engine.Check(down, At(1)));
        Assert.Empty(engine.Check(down, At(30)));
        engine.Check(Temps(50), At(31));
        Assert.Single(engine.Check(down, At(32)));
    }

    [Fact]
    public void Sin_servicio_desde_el_principio_no_avisa()
    {
        var engine = new AlertEngine();

        Assert.Empty(engine.Check(new AlertInput(ServiceUp: false, null, null, []), At(0)));
    }
}
