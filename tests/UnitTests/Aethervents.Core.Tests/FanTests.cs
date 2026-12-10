using Aethervents.Core.Fans;

namespace Aethervents.Core.Tests;

public class FanChannelLogicTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void Un_canal_sin_tocar_no_recibe_ordenes()
    {
        var fan = new FanChannelLogic("c");

        Assert.Equal(FanDecision.None, fan.Evaluate(At(0), rpm: 800, duty: 45, false, false));
        Assert.Equal(FanMode.Bios, fan.Mode);
    }

    [Fact]
    public void Manual_escribe_el_porcentaje_y_no_lo_repite_si_el_chip_lo_mantiene()
    {
        var fan = new FanChannelLogic("c");
        Assert.Null(fan.TrySetManual(55));

        Assert.Equal(FanDecision.Set(55), fan.Evaluate(At(0), 800, 45, false, false));
        Assert.Equal(FanDecision.None, fan.Evaluate(At(2), 900, 55, false, false));
    }

    [Fact]
    public void Si_la_BIOS_pisa_el_valor_se_vuelve_a_escribir()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(55);
        fan.Evaluate(At(0), 800, 45, false, false);

        Assert.Equal(FanDecision.Set(55), fan.Evaluate(At(2), 800, 40, false, false));
    }

    [Theory]
    [InlineData(5f, 30f)]
    [InlineData(29.4f, 30f)]
    [InlineData(150f, 100f)]
    [InlineData(float.NaN, 30f)]
    public void El_porcentaje_manual_se_limita(float requested, float expected)
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(requested);

        Assert.Equal(expected, fan.ManualDuty);
    }

    [Fact]
    public void Volver_a_la_BIOS_devuelve_el_control_una_sola_vez()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(60);
        fan.Evaluate(At(0), 800, 45, false, false);

        fan.SetBios();
        Assert.Equal(FanDecision.Default, fan.Evaluate(At(2), 800, 60, false, false));
        Assert.Equal(FanDecision.None, fan.Evaluate(At(4), 800, 45, false, false));
    }

    [Fact]
    public void Una_bomba_rapida_se_bloquea_y_vuelve_a_la_BIOS()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(60);
        fan.Evaluate(At(0), 2000, 45, false, false);

        var decision = fan.Evaluate(At(2), 4054, 60, false, false);

        Assert.Equal(FanDecision.Default, decision);
        Assert.True(fan.IsLocked);
        Assert.True(fan.PumpJustDetected);
        Assert.Equal(FanMode.Bios, fan.Mode);
        Assert.NotNull(fan.TrySetManual(80));
        Assert.NotNull(fan.TryIdentify(At(3)));
    }

    [Fact]
    public void Bomba_detectada_sin_haberla_tocado_no_recibe_ordenes()
    {
        var fan = new FanChannelLogic("c");

        Assert.Equal(FanDecision.None, fan.Evaluate(At(0), 4054, 24, false, false));
        Assert.True(fan.IsLocked);
    }

    [Fact]
    public void Al_100_sin_RPM_en_la_BIOS_se_trata_como_bomba()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), rpm: 0, duty: 100, false, false);

        Assert.True(fan.IsLocked);
    }

    [Fact]
    public void Bomba_conocida_esta_bloqueada_desde_el_principio()
    {
        var fan = new FanChannelLogic("c", knownPump: true);

        Assert.True(fan.IsLocked);
        Assert.False(fan.PumpJustDetected);
        Assert.NotNull(fan.TrySetManual(50));
    }

    [Fact]
    public void Identificar_pone_el_100_durante_10_s_y_devuelve_a_la_BIOS()
    {
        var fan = new FanChannelLogic("c");
        Assert.Null(fan.TryIdentify(At(0)));

        Assert.Equal(FanDecision.Set(100), fan.Evaluate(At(0), 800, 45, false, false));
        Assert.Equal(7, fan.IdentifySecondsLeft(At(3)));
        Assert.Equal(FanDecision.None, fan.Evaluate(At(5), 1800, 100, false, false));
        Assert.Equal(FanDecision.Default, fan.Evaluate(At(10.5), 1800, 100, false, false));
        Assert.Null(fan.IdentifySecondsLeft(At(10.5)));
        Assert.False(fan.IsLocked); // al 100 % con RPM no es una bomba
    }

    [Fact]
    public void Identificar_en_manual_vuelve_al_porcentaje_manual()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(40);
        fan.Evaluate(At(0), 700, 45, false, false);
        fan.TryIdentify(At(1));

        Assert.Equal(FanDecision.Set(100), fan.Evaluate(At(1), 700, 40, false, false));
        Assert.Equal(FanDecision.Set(40), fan.Evaluate(At(12), 1800, 100, false, false));
    }

    [Fact]
    public void Identificar_un_canal_sin_nada_conectado_no_lo_bloquea_al_terminar()
    {
        var fan = new FanChannelLogic("c");
        fan.TryIdentify(At(0));
        fan.Evaluate(At(0), 0, 45, false, false);
        fan.Evaluate(At(5), 0, 100, false, false);

        Assert.Equal(FanDecision.Default, fan.Evaluate(At(11), 0, 100, false, false));
        Assert.False(fan.IsLocked);
    }

    [Fact]
    public void Ventilador_parado_en_manual_vuelve_a_la_BIOS_a_los_6_s()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(30);
        fan.Evaluate(At(0), 600, 45, false, false);

        Assert.Equal(FanDecision.None, fan.Evaluate(At(2), 0, 30, false, false));
        Assert.Equal(FanDecision.None, fan.Evaluate(At(6), 0, 30, false, false));
        Assert.Equal(FanDecision.Default, fan.Evaluate(At(8.1), 0, 30, false, false));
        Assert.Equal(FanMode.Bios, fan.Mode);
        Assert.NotNull(fan.Warning);
    }

    [Fact]
    public void Un_cero_suelto_no_cuenta_como_parado()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(30);
        fan.Evaluate(At(0), 600, 45, false, false);
        fan.Evaluate(At(2), 0, 30, false, false);
        fan.Evaluate(At(4), 550, 30, false, false);

        fan.Evaluate(At(6), 0, 30, false, false);
        Assert.Equal(FanMode.Manual, fan.Mode);
    }

    [Fact]
    public void Sin_RPM_los_manuales_vuelven_a_la_BIOS()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(50);
        fan.Evaluate(At(0), 800, 45, false, false);

        Assert.Equal(FanDecision.Default, fan.Evaluate(At(2), rpm: null, 50, false, false));
        Assert.Equal(FanMode.Bios, fan.Mode);
        Assert.NotNull(fan.Warning);
    }

    [Fact]
    public void Manual_sin_RPM_desde_el_principio_no_llega_a_escribir()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(50);

        Assert.Equal(FanDecision.None, fan.Evaluate(At(0), rpm: null, 45, false, false));
        Assert.Equal(FanMode.Bios, fan.Mode);
    }

    [Fact]
    public void Identificar_sin_RPM_esta_permitido_porque_solo_sube_al_100()
    {
        var fan = new FanChannelLogic("c");
        fan.TryIdentify(At(0));

        Assert.Equal(FanDecision.Set(100), fan.Evaluate(At(0), rpm: null, 45, false, false));
    }

    [Fact]
    public void Sin_temperatura_los_manuales_vuelven_a_la_BIOS()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(50);
        fan.Evaluate(At(0), 800, 45, false, false);

        Assert.Equal(FanDecision.Default, fan.Evaluate(At(2), 800, 50, false, sensorsLost: true));
        Assert.Equal(FanMode.Bios, fan.Mode);
    }

    [Fact]
    public void Temperatura_alta_sube_los_manuales_al_100_y_despues_vuelven()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(40);
        fan.Evaluate(At(0), 700, 45, false, false);

        Assert.Equal(FanDecision.Set(100), fan.Evaluate(At(2), 700, 40, thermalOverride: true, false));
        Assert.Equal(FanDecision.Set(40), fan.Evaluate(At(4), 1800, 100, thermalOverride: false, false));
    }

    [Fact]
    public void Temperatura_alta_no_toca_los_canales_de_la_BIOS() =>
        Assert.Equal(FanDecision.None, new FanChannelLogic("c").Evaluate(At(0), 700, 45, true, false));

    [Fact]
    public void Al_parar_el_servicio_se_devuelve_lo_tocado()
    {
        var touched = new FanChannelLogic("a");
        touched.TrySetManual(50);
        touched.Evaluate(At(0), 800, 45, false, false);

        Assert.Equal(FanDecision.Default, touched.Shutdown());
        Assert.Equal(FanDecision.None, new FanChannelLogic("b").Shutdown());
    }
}

public class ThermalGuardTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Se_activa_al_calentarse_y_se_desactiva_con_histeresis()
    {
        var guard = new ThermalGuard();
        guard.Update(T0, 60, 50);
        Assert.False(guard.Override);

        guard.Update(T0, 91, 50);
        Assert.True(guard.Override);

        guard.Update(T0, 85, 50); // entre 80 y 90: sigue activo
        Assert.True(guard.Override);

        guard.Update(T0, 79, 50);
        Assert.False(guard.Override);
    }

    [Fact]
    public void La_GPU_tambien_activa_la_proteccion()
    {
        var guard = new ThermalGuard();
        guard.Update(T0, 50, 86);
        Assert.True(guard.Override);
    }

    [Fact]
    public void Sin_temperatura_de_CPU_durante_10_s_se_considera_perdida()
    {
        var guard = new ThermalGuard();
        guard.Update(T0, null, 50);
        Assert.False(guard.SensorsLost);

        guard.Update(T0.AddSeconds(10), null, 50);
        Assert.True(guard.SensorsLost);

        guard.Update(T0.AddSeconds(12), 40, 50);
        Assert.False(guard.SensorsLost);
    }
}
