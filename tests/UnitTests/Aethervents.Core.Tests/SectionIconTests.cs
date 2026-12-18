using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

public class SectionIconTests
{
    [Fact]
    public void Cada_tipo_de_sensor_tiene_su_icono()
    {
        foreach (var kind in Enum.GetValues<SensorKind>())
            Assert.True(SectionIcon.UsesFanDrawing(kind) || SectionIcon.Glyph(kind).Length == 1, kind.ToString());
    }

    [Fact]
    public void Los_iconos_no_se_repiten()
    {
        var glyphs = Enum.GetValues<SensorKind>().Where(k => !SectionIcon.UsesFanDrawing(k)).Select(SectionIcon.Glyph).ToList();
        Assert.Equal(glyphs.Count, glyphs.Distinct().Count());
    }

    [Fact]
    public void Temperatura_lleva_el_termometro_de_la_app_y_ventiladores_el_dibujo()
    {
        Assert.Equal("\uE9CA", SectionIcon.Glyph(SensorKind.Temperature));
        Assert.True(SectionIcon.UsesFanDrawing(SensorKind.Fan));
        Assert.False(SectionIcon.UsesFanDrawing(SensorKind.Temperature));
    }

    [Fact]
    public void Los_componentes_tambien_tienen_icono()
    {
        foreach (var kind in Enum.GetValues<HardwareKind>())
            Assert.Equal(1, SectionIcon.Glyph(kind).Length);
    }
}
