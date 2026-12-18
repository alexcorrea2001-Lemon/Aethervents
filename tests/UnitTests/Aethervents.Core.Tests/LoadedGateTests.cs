using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

/// <summary>H5: una pantalla no guarda nada hasta tener los ajustes del servicio.</summary>
public class LoadedGateTests
{
    [Fact]
    public void Antes_de_recibir_los_ajustes_del_servicio_no_se_guarda()
    {
        var gate = new LoadedGate();

        Assert.False(gate.CanSave);
    }

    [Fact]
    public void Con_los_ajustes_del_servicio_ya_se_puede_guardar()
    {
        var gate = new LoadedGate();

        gate.MarkLoaded();

        Assert.True(gate.CanSave);
    }
}
