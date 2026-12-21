using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

public class ChartSelectionMemoryTests
{
    [Fact]
    public void Al_principio_no_hay_nada_recordado()
    {
        var memory = new ChartSelectionMemory();
        Assert.False(memory.HasState);
        Assert.Empty(memory.Ids);
        Assert.Equal(300, memory.Seconds);
    }

    [Fact]
    public void Recuerda_los_sensores_y_el_rango()
    {
        var memory = new ChartSelectionMemory();
        memory.Remember(["a", "b"], 600);
        Assert.True(memory.HasState);
        Assert.Equal(["a", "b"], memory.Ids);
        Assert.Equal(600, memory.Seconds);
    }

    [Fact]
    public void Quitar_todo_tambien_se_recuerda_y_no_vuelven_los_de_serie()
    {
        var memory = new ChartSelectionMemory();
        memory.Remember(["a"], 300);
        memory.Remember([], 300);
        Assert.True(memory.HasState);
        Assert.Empty(memory.Ids);
    }

    [Fact]
    public void Guarda_una_copia_de_la_lista()
    {
        var memory = new ChartSelectionMemory();
        var source = new List<string> { "a" };
        memory.Remember(source, 60);
        source.Add("b");
        Assert.Equal(["a"], memory.Ids);
    }
}

public class FanPresenceTests
{
    [Fact]
    public void Un_ventilador_que_no_se_ha_visto_se_da_por_existente()
    {
        Assert.True(new FanPresence().HasFan("/lpc/x/0/fan/1"));
    }

    [Fact]
    public void Un_ventilador_que_siempre_marca_cero_no_existe()
    {
        var presence = new FanPresence();
        presence.Observe("/lpc/x/0/fan/1", 0f);
        presence.Observe("/lpc/x/0/fan/1", 0f);
        Assert.False(presence.HasFan("/lpc/x/0/fan/1"));
    }

    [Fact]
    public void Un_ventilador_que_giro_sigue_existiendo_aunque_ahora_este_parado()
    {
        var presence = new FanPresence();
        presence.Observe("/lpc/x/0/fan/2", 720f);
        presence.Observe("/lpc/x/0/fan/2", 0f);
        Assert.True(presence.HasFan("/lpc/x/0/fan/2"));
    }

    [Fact]
    public void Una_lectura_vacia_no_cambia_nada()
    {
        var presence = new FanPresence();
        presence.Observe("/lpc/x/0/fan/3", null);
        Assert.True(presence.HasFan("/lpc/x/0/fan/3"));
    }

    [Fact]
    public void Un_control_sigue_a_su_ventilador()
    {
        var presence = new FanPresence();
        presence.Observe("/lpc/x/0/fan/7", 0f);
        presence.Observe("/lpc/x/0/fan/2", 700f);
        Assert.False(presence.ControlHasFan("/lpc/x/0/control/7"));
        Assert.True(presence.ControlHasFan("/lpc/x/0/control/2"));
    }

    [Fact]
    public void Un_control_sin_ventilador_de_pareja_se_deja_como_esta()
    {
        Assert.True(new FanPresence().ControlHasFan("/gpu/0/control/1x"));
        Assert.True(new FanPresence().ControlHasFan("sin-pareja"));
    }
}

public class ClockFormatTests
{
    [Theory]
    [InlineData(99.8f, "99,8")]
    [InlineData(100f, "100")]
    [InlineData(800f, "800")]
    [InlineData(4688.4f, "4688")]
    [InlineData(0f, "0")]
    public void Las_frecuencias_bajas_enseñan_un_decimal_si_lo_tienen(float mhz, string expected) =>
        Assert.Equal(expected, ClockFormat.Text(mhz));
}
