using Aethervents.Core.Fans;

namespace Aethervents.Core.Tests;

public class FanChipsTestedTests
{
    [Theory]
    [InlineData("/lpc/nct6798d/0", true)]   // Nuvoton de la ASUS TUF B660-PLUS (equipo de referencia)
    [InlineData("/LPC/NCT6798D/0", true)]
    [InlineData("/gpu-nvidia/0", true)]     // Gráficas NVIDIA: la RTX 3070 de referencia; todas usan la misma API
    [InlineData("/lpc/it8689e/0", false)]   // Otra marca de chip de placa
    [InlineData("/lpc/nct6799d/0", false)]  // Otro Nuvoton parecido, pero no probado
    [InlineData("/gpu-amd/0", false)]
    [InlineData("/corsair/commanderpro/0", false)]
    public void Solo_el_hardware_de_referencia_cuenta_como_probado(string chipId, bool tested)
    {
        Assert.Equal(tested, FanChips.IsTested(chipId));
    }

    [Fact]
    public void Sin_dato_del_chip_no_se_marca()
    {
        // Un servicio antiguo no manda el chip: mejor no llenar la pantalla de etiquetas.
        Assert.True(FanChips.IsTested(null));
    }
}
