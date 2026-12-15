using Aethervents.Core.Fans;

namespace Aethervents.Core.Tests;

public class FanChipsTests
{
    [Theory]
    [InlineData("SuperIO", true)]
    [InlineData("GpuNvidia", true)]
    [InlineData("GpuAmd", true)]
    [InlineData("Cooler", true)]
    [InlineData("EmbeddedController", false)]
    [InlineData("GpuIntel", false)]
    [InlineData("Cpu", false)]
    public void Solo_se_controlan_chips_de_placa_graficas_y_refrigeraciones(string type, bool expected)
    {
        Assert.Equal(expected, FanChips.IsControllable(type));
    }

    [Theory]
    [InlineData("GpuNvidia", true)]
    [InlineData("GpuAmd", true)]
    [InlineData("SuperIO", false)]
    [InlineData("Cooler", false)]
    public void Sabe_cuales_son_graficas(string type, bool expected)
    {
        Assert.Equal(expected, FanChips.IsGpu(type));
    }

    [Fact]
    public void Orden_placa_luego_refrigeracion_luego_graficas()
    {
        string[] sorted = new[] { "GpuAmd", "Cooler", "SuperIO", "GpuNvidia" }.OrderBy(FanChips.Order).ToArray();

        Assert.Equal("SuperIO", sorted[0]);
        Assert.Equal("Cooler", sorted[1]);
        Assert.All(sorted[2..], t => Assert.True(FanChips.IsGpu(t)));
    }

    [Theory]
    [InlineData("Pump", true)]
    [InlineData("Pump Control", true)]
    [InlineData("AIO Pump", true)]
    [InlineData("Bomba", true)]
    [InlineData("Fan #1", false)]
    [InlineData("Fan Control #2", false)]
    public void Reconoce_una_bomba_por_su_nombre(string name, bool expected)
    {
        Assert.Equal(expected, FanChips.IsPumpName(name));
    }
}
