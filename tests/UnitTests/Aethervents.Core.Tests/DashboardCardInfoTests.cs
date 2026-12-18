using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

/// <summary>C9: cada tarjeta de «Personalizar» lleva icono y una frase de lo que enseña.</summary>
public class DashboardCardInfoTests
{
    [Fact]
    public void Cada_tarjeta_tiene_frase()
    {
        foreach (var id in DashboardLayout.DefaultOrder)
            Assert.EndsWith(".", DashboardLayout.Description(id));
    }

    [Fact]
    public void Cada_tarjeta_tiene_icono_o_el_dibujo_del_ventilador()
    {
        foreach (var id in DashboardLayout.DefaultOrder)
            Assert.True(DashboardLayout.UsesFanDrawing(id) || DashboardLayout.Glyph(id).Length == 1, id);
        Assert.True(DashboardLayout.UsesFanDrawing(DashboardLayout.Fans));
        Assert.False(DashboardLayout.UsesFanDrawing(DashboardLayout.Cpu));
    }

    [Fact]
    public void Los_grupos_de_Personalizar_separan_las_cifras_grandes()
    {
        Assert.Equal("Cifras grandes", DashboardLayout.GroupTitle(DashboardLayout.Cpu));
        Assert.Equal("Tarjetas de abajo", DashboardLayout.GroupTitle(DashboardLayout.Storage));
    }

    [Fact]
    public void Una_tarjeta_desconocida_no_rompe_nada()
    {
        Assert.Equal("", DashboardLayout.Description("x"));
        Assert.Equal("\uE80F", DashboardLayout.Glyph("x"));
    }
}
