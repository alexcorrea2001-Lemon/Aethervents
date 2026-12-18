using Aethervents.Core.Alerts;

namespace Aethervents.Core.Tests;

public class SystemHealthTests
{
    private static FanAlertInput Fan(string name, float rpm, float duty = 30, bool pump = false) =>
        new(name, name, rpm, duty, EverSpun: true, IsPump: pump);

    private static AlertInput Ok(params FanAlertInput[] fans) => new(true, 45, 40, fans);

    [Fact]
    public void Sin_problemas_no_hay_nada_que_contar()
    {
        Assert.Empty(SystemHealth.Check(Ok(Fan("AIO", 737), Fan("Bomba", 4066, pump: true)), thermalOverride: false, sensorsLost: false));
    }

    [Fact]
    public void Usa_las_mismas_reglas_que_las_notificaciones()
    {
        var input = new AlertInput(true, AlertEngine.CpuHot, AlertEngine.GpuHot,
        [
            Fan("Caja", 0, duty: AlertEngine.FanStopDuty),
            Fan("Bomba", 400, pump: true),
        ]);

        var issues = SystemHealth.Check(input, thermalOverride: false, sensorsLost: false);

        Assert.Equal(4, issues.Count);
        Assert.Contains(issues, i => i.Text.Contains("Procesador") && i.Level == HealthLevel.Critical);
        Assert.Contains(issues, i => i.Text.Contains("gráfica") && i.Level == HealthLevel.Critical);
        Assert.Contains(issues, i => i.Text.Contains("«Bomba»") && i.Level == HealthLevel.Critical);
        Assert.Contains(issues, i => i.Text.Contains("«Caja»") && i.Level == HealthLevel.Warning);
    }

    [Fact]
    public void Lo_grave_va_primero()
    {
        var input = new AlertInput(true, 50, 40, [Fan("Caja", 0, duty: 60), Fan("Bomba", 100, pump: true)]);

        var issues = SystemHealth.Check(input, thermalOverride: false, sensorsLost: false);

        Assert.Equal(HealthLevel.Critical, issues[0].Level);
        Assert.Equal(HealthLevel.Warning, issues[1].Level);
    }

    [Fact]
    public void Un_ventilador_parado_a_poco_porcentaje_no_es_problema()
    {
        // Por debajo del 40 % algunos ventiladores se paran a propósito.
        Assert.Empty(SystemHealth.Check(Ok(Fan("Caja", 0, duty: 25)), false, false));
    }

    [Fact]
    public void Un_conector_que_nunca_giro_no_cuenta()
    {
        var empty = new FanAlertInput("f1", "Fan #1", 0, 60, EverSpun: false, IsPump: false);
        Assert.Empty(SystemHealth.Check(Ok(empty), false, false));
    }

    [Fact]
    public void Servicio_caido_sensores_perdidos_y_calor_tambien_se_dicen()
    {
        var down = SystemHealth.Check(new AlertInput(false, null, null, []), false, false);
        Assert.Single(down);
        Assert.Equal(HealthLevel.Critical, down[0].Level);

        Assert.Contains(SystemHealth.Check(Ok(), thermalOverride: false, sensorsLost: true), i => i.Level == HealthLevel.Critical);
        Assert.Contains(SystemHealth.Check(Ok(), thermalOverride: true, sensorsLost: false), i => i.Level == HealthLevel.Warning);
    }

    [Theory]
    [InlineData(0, "Todo en orden · 3 activos")]
    [InlineData(1, "«Caja» no gira aunque recibe el 60 %")]
    [InlineData(2, "«Caja» no gira aunque recibe el 60 % · y 1 aviso más")]
    [InlineData(3, "«Caja» no gira aunque recibe el 60 % · y 2 avisos más")]
    public void La_linea_del_inicio_resume_los_avisos(int count, string expected)
    {
        var issues = Enumerable.Range(0, count)
            .Select(_ => new HealthIssue(HealthLevel.Warning, "«Caja» no gira aunque recibe el 60 %"))
            .ToList();

        Assert.Equal(expected, SystemHealth.Summary(issues, spinning: 3));
    }

    [Fact]
    public void Con_un_solo_ventilador_activo_va_en_singular()
    {
        Assert.Equal("Todo en orden · 1 activo", SystemHealth.Summary([], spinning: 1));
    }
}
