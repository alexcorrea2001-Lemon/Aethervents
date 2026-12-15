using System.Text.Json;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

public class SensorNamingTests
{
    [Theory]
    [InlineData(HardwareKind.Gpu, SensorKind.Load, "D3D Copy")]
    [InlineData(HardwareKind.Gpu, SensorKind.Load, "D3D Overlay")]
    [InlineData(HardwareKind.Gpu, SensorKind.Load, "D3D Security_1")]
    [InlineData(HardwareKind.Cpu, SensorKind.Load, "CPU Core #1 Thread #2")]
    [InlineData(HardwareKind.Cpu, SensorKind.Load, "CPU Core #10")]
    [InlineData(HardwareKind.Cpu, SensorKind.Voltage, "P-Core #3")]
    [InlineData(HardwareKind.Cpu, SensorKind.Voltage, "E-Core #1")]
    [InlineData(HardwareKind.SuperIo, SensorKind.Voltage, "Voltage #11")]
    public void Sensores_de_ruido(HardwareKind hw, SensorKind kind, string name) =>
        Assert.True(SensorNaming.IsNoise(hw, kind, name));

    [Theory]
    [InlineData(HardwareKind.Gpu, SensorKind.Load, "D3D 3D")]
    [InlineData(HardwareKind.Gpu, SensorKind.Load, "GPU Core")]
    [InlineData(HardwareKind.Cpu, SensorKind.Load, "CPU Total")]
    [InlineData(HardwareKind.Cpu, SensorKind.Load, "CPU Core Max")]
    [InlineData(HardwareKind.Cpu, SensorKind.Voltage, "CPU Core")]
    [InlineData(HardwareKind.Cpu, SensorKind.Temperature, "P-Core #1")]
    [InlineData(HardwareKind.SuperIo, SensorKind.Voltage, "Vcore")]
    [InlineData(HardwareKind.SuperIo, SensorKind.Voltage, "+3.3V")]
    [InlineData(HardwareKind.SuperIo, SensorKind.Fan, "Fan #1")]
    [InlineData(HardwareKind.Storage, SensorKind.Temperature, "Composite Temperature")]
    public void Sensores_utiles_se_mantienen(HardwareKind hw, SensorKind kind, string name) =>
        Assert.False(SensorNaming.IsNoise(hw, kind, name));
}

public class SensorPreferencesTests
{
    private const string Fan6 = "/lpc/nct6798d/0/fan/5";
    private const string Control6 = "/lpc/nct6798d/0/control/5";

    [Fact]
    public void Sin_nombre_propio_se_usa_el_del_sensor() =>
        Assert.Equal("Fan #6", new SensorPreferences().DisplayName(Fan6, "Fan #6", SensorKind.Fan));

    [Fact]
    public void El_nombre_elegido_gana_y_se_recorta()
    {
        var prefs = new SensorPreferences();
        prefs.SetName(Fan6, "  Bomba AIO \t");

        Assert.Equal("Bomba AIO", prefs.DisplayName(Fan6, "Fan #6", SensorKind.Fan));
    }

    [Fact]
    public void Nombre_vacio_restaura_el_original()
    {
        var prefs = new SensorPreferences();
        prefs.SetName(Fan6, "Bomba");
        prefs.SetName(Fan6, "   ");

        Assert.Equal("Fan #6", prefs.DisplayName(Fan6, "Fan #6", SensorKind.Fan));
    }

    [Fact]
    public void Nombre_demasiado_largo_se_recorta()
    {
        var prefs = new SensorPreferences();
        prefs.SetName(Fan6, new string('x', 200));

        Assert.Equal(SensorPreferences.MaxNameLength, prefs.Names[Fan6].Length);
    }

    [Fact]
    public void El_control_de_un_ventilador_toma_su_nombre()
    {
        var prefs = new SensorPreferences();
        prefs.SetName(Fan6, "Frontal");

        Assert.Equal("Frontal (control)", prefs.DisplayName(Control6, "Fan #6", SensorKind.Control));
        Assert.Equal("Fan #6 (control)", new SensorPreferences().DisplayName(Control6, "Fan #6", SensorKind.Control));
    }

    [Fact]
    public void Id_del_ventilador_emparejado() =>
        Assert.Equal(Fan6, SensorPreferences.PairedFanId(Control6));

    [Fact]
    public void Visibilidad_sigue_la_regla_salvo_que_el_usuario_diga_otra_cosa()
    {
        var prefs = new SensorPreferences();
        Assert.True(prefs.IsVisible("a", isNoise: false));
        Assert.False(prefs.IsVisible("b", isNoise: true));

        prefs.SetVisible("a", false, isNoise: false);
        prefs.SetVisible("b", true, isNoise: true);
        Assert.False(prefs.IsVisible("a", false));
        Assert.True(prefs.IsVisible("b", true));

        // Volver al valor que daría la regla no deja rastro en el archivo.
        prefs.SetVisible("a", true, isNoise: false);
        prefs.SetVisible("b", false, isNoise: true);
        Assert.Empty(prefs.Visibility);
    }

    [Fact]
    public void Funcion_del_ventilador()
    {
        var prefs = new SensorPreferences();
        Assert.Equal(FanRole.Unspecified, prefs.RoleOf(Fan6));

        prefs.SetRole(Fan6, FanRole.Pump);
        Assert.Equal(FanRole.Pump, prefs.RoleOf(Fan6));

        prefs.SetRole(Fan6, FanRole.Unspecified);
        Assert.Empty(prefs.FanRoles);
    }

    [Fact]
    public void Se_guarda_y_se_lee_en_JSON()
    {
        var prefs = new SensorPreferences();
        prefs.SetName(Fan6, "Bomba AIO");
        prefs.SetRole(Fan6, FanRole.Pump);
        prefs.SetVisible("x", false, isNoise: false);

        string json = JsonSerializer.Serialize(prefs, SettingsJson.Default.SensorPreferences);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.SensorPreferences)!;

        Assert.Contains("\"Pump\"", json);
        Assert.Equal("Bomba AIO", back.Names[Fan6]);
        Assert.Equal(FanRole.Pump, back.RoleOf(Fan6));
        Assert.False(back.IsVisible("x", false));
    }

    [Fact]
    public void Archivo_editado_a_mano_se_limpia()
    {
        var prefs = JsonSerializer.Deserialize(
            """{"names":{"":"sin id","a":"   ","b":"ok"},"fanRoles":{"c":"unspecified"}}""",
            SettingsJson.Default.SensorPreferences)!;
        prefs.Normalize();

        Assert.Equal(new[] { "b" }, prefs.Names.Keys);
        Assert.Empty(prefs.FanRoles);
    }
}

public class ChartScaleTests
{
    [Fact]
    public void Temperaturas_en_pasos_de_10()
    {
        var scale = ChartScale.ForUnit("°C", 24, 38, previous: null, minSpan: 5, nonNegative: true);

        Assert.Equal(new ChartScale(20, 40, 10), scale);
    }

    [Fact]
    public void Temperaturas_con_al_menos_20_grados_de_eje()
    {
        var scale = ChartScale.ForUnit("°C", 38, 38.4, previous: null, minSpan: 5, nonNegative: true);

        Assert.Equal(10, scale.Step);
        Assert.True(scale.Max - scale.Min >= 20);
        Assert.True(scale.Min <= 38 && scale.Max >= 38.4);
    }

    [Fact]
    public void Porcentajes_siempre_de_0_a_100()
    {
        Assert.Equal(new ChartScale(0, 100, 20), ChartScale.ForUnit("%", 3, 18, previous: null, minSpan: 5, nonNegative: true));
    }

    [Fact]
    public void No_salta_mientras_los_datos_caben_en_el_eje_anterior()
    {
        var previous = new ChartScale(20, 50, 10);

        var scale = ChartScale.ForUnit("°C", 31, 38, previous, minSpan: 5, nonNegative: true);

        Assert.Equal(previous, scale);
    }

    [Fact]
    public void Crece_si_los_datos_se_salen()
    {
        var scale = ChartScale.ForUnit("°C", 25, 47, new ChartScale(20, 40, 10), minSpan: 5, nonNegative: true);

        Assert.Equal(new ChartScale(20, 50, 10), scale);
    }

    [Fact]
    public void Encoge_si_el_eje_anterior_sobra_mucho()
    {
        var scale = ChartScale.ForUnit("°C", 30, 38, new ChartScale(0, 100, 10), minSpan: 5, nonNegative: true);

        Assert.Equal(new ChartScale(20, 40, 10), scale);
    }

    [Fact]
    public void Otras_unidades_tambien_se_mantienen_estables()
    {
        var first = ChartScale.ForUnit("RPM", 800, 900, previous: null, minSpan: 5, nonNegative: true);
        var second = ChartScale.ForUnit("RPM", 820, 880, first, minSpan: 5, nonNegative: true);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Temperaturas_dan_marcas_redondas()
    {
        var scale = ChartScale.Nice(24, 38, minSpan: 10, nonNegative: true);

        Assert.True(scale.Min <= 24 && scale.Max >= 38);
        Assert.All(scale.Ticks(), t => Assert.Equal(0, t % 5));
        Assert.InRange(scale.Ticks().Count(), 3, 7);
    }

    [Fact]
    public void Una_temperatura_estable_no_se_estira()
    {
        var scale = ChartScale.Nice(38, 38.4, minSpan: 10, nonNegative: true);

        Assert.True(scale.Max - scale.Min >= 10);
        Assert.True(scale.Max - scale.Min <= 20);
    }

    [Fact]
    public void Ventilador_parado_empieza_en_cero()
    {
        var scale = ChartScale.Nice(0, 0, minSpan: 5, nonNegative: true);

        Assert.Equal(0, scale.Min);
        Assert.True(scale.Max >= 5);
    }

    [Fact]
    public void RPM_grandes_usan_pasos_de_cientos_o_miles()
    {
        var scale = ChartScale.Nice(500, 4100, minSpan: 5, nonNegative: true);

        Assert.Equal(0, scale.Min);
        Assert.True(scale.Max >= 4100);
        Assert.True(scale.Step >= 500);
        Assert.All(scale.Ticks(), t => Assert.Equal(0, t % scale.Step));
    }

    [Fact]
    public void Datos_negativos_si_se_permiten()
    {
        var scale = ChartScale.Nice(-12, -3, minSpan: 5, nonNegative: false);

        Assert.True(scale.Min <= -12 && scale.Max >= -3);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(20, 21)]
    [InlineData(30.5, 99.5)]
    [InlineData(-5, 5)]
    public void Siempre_cubre_los_datos(double min, double max)
    {
        var scale = ChartScale.Nice(min, max, minSpan: 5, nonNegative: false);

        Assert.True(scale.Min <= min + 1e-9 && scale.Max >= max - 1e-9);
        Assert.True(scale.Step > 0);
    }
}
