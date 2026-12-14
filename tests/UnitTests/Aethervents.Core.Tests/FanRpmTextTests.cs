using Aethervents.Core.Fans;

namespace Aethervents.Core.Tests;

public class FanRpmTextTests
{
    [Fact]
    public void Sin_lecturas_dice_sin_sensor()
    {
        Assert.Equal(new FanRpmText("Sin sensor", "", false), FanRpmText.For([null], 40));
    }

    [Fact]
    public void A_cero_y_sin_potencia_esta_parado()
    {
        Assert.Equal(new FanRpmText("Parado", "", false), FanRpmText.For([0f], 0));
        Assert.Equal(new FanRpmText("Parado", "", false), FanRpmText.For([0f], null));
    }

    [Fact]
    public void A_cero_con_potencia_no_dice_parado_sino_que_no_gira()
    {
        var text = FanRpmText.For([0f], 29);

        Assert.Equal("0", text.Text);
        Assert.Equal("RPM", text.Unit);
        Assert.True(text.NotSpinning);
    }

    [Fact]
    public void Girando_junta_las_rpm_del_grupo()
    {
        Assert.Equal(new FanRpmText("827 · 822", "RPM", false), FanRpmText.For([827f, 822.4f], 29));
        Assert.Equal(new FanRpmText("574 · —", "RPM", false), FanRpmText.For([574f, null], 29));
    }

    [Fact]
    public void Las_rpm_van_sin_separador_de_miles()
    {
        Assert.Equal("4066", FanRpmText.For([4066f], 31).Text);
    }

    [Fact]
    public void Para_una_linea_junta_texto_y_unidad()
    {
        Assert.Equal("Parado", FanRpmText.For([0f], 0).Line);
        Assert.Equal("0 RPM", FanRpmText.For([0f], 29).Line);
        Assert.Equal("827 · 822 RPM", FanRpmText.For([827f, 822f], 29).Line);
    }

    [Fact]
    public void Un_conector_que_nunca_ha_girado_dice_sin_ventilador()
    {
        var text = FanRpmText.For([0f], 29, everSpun: false);

        Assert.Equal(new FanRpmText("Sin ventilador", "", false, NoFan: true), text);
        Assert.Equal("Sin ventilador", FanRpmText.For([0f], 0, everSpun: false).Line);
        Assert.Equal("Sin ventilador", FanRpmText.For([0f, 0f], 100, everSpun: false).Line);
    }

    [Fact]
    public void Si_alguna_vez_giro_y_ahora_no_gira_sigue_diciendo_0_RPM()
    {
        var text = FanRpmText.For([0f], 29, everSpun: true);

        Assert.True(text.NotSpinning);
        Assert.False(text.NoFan);
        Assert.Equal("0 RPM", text.Line);
    }
}

public class FanDutyToleranceTests
{
    [Fact]
    public void Dos_puntos_por_debajo_cuenta_como_alcanzado()
    {
        // El chip escribe 31 % y lo lee como 29 %: no es «subiendo».
        Assert.True(FanLimits.Reached(29, 31));
        Assert.True(FanLimits.Reached(34, 31));
    }

    [Fact]
    public void Mas_de_tres_puntos_no_esta_alcanzado()
    {
        Assert.False(FanLimits.Reached(27, 31));
        Assert.False(FanLimits.Reached(35, 31));
    }

    [Fact]
    public void Sin_lectura_no_esta_alcanzado()
    {
        Assert.False(FanLimits.Reached(null, 31));
    }
}
