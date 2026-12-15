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
        // Empieza en Auto, que con el modo general en BIOS no toca nada.
        Assert.Equal(FanMode.Auto, fan.Mode);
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
    [InlineData(5f, 20f)]
    [InlineData(19.4f, 20f)]
    [InlineData(25.4f, 25f)]
    [InlineData(150f, 100f)]
    [InlineData(float.NaN, 20f)]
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
    public void Un_ventilador_de_grafica_rapido_no_es_una_bomba()
    {
        var fan = new FanChannelLogic("gpu", canBePump: false);
        fan.TryIdentify(At(0));

        Assert.Equal(FanDecision.Set(100), fan.Evaluate(At(0), 3200, 100, false, false));
        Assert.False(fan.IsLocked);
        fan.Evaluate(At(11), 3000, 100, false, false);
        Assert.False(fan.IsLocked); // al 100 % y sin tocar tampoco
    }

    [Fact]
    public void Grafica_parada_por_su_modo_0_RPM_se_puede_poner_en_marcha()
    {
        var fan = new FanChannelLogic("gpu", canBePump: false);

        // En reposo la gráfica para sus ventiladores: Auto los arranca al mínimo y no cuenta como «parado».
        Assert.Equal(FanDecision.Set(30), fan.Evaluate(At(0), 0, 0, false, false, autoDuty: 30));
        Assert.Equal(FanDecision.None, fan.Evaluate(At(8), 0, 30, false, false, autoDuty: 30));
        Assert.Equal(FanMode.Auto, fan.Mode);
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
    public void Desbloquear_un_conector_al_100_sin_rpm_no_vuelve_a_bloquearse()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), rpm: 0, duty: 100, false, false);
        Assert.True(fan.IsLocked);

        Assert.Null(fan.UnlockPump(rpm: 0));
        fan.Evaluate(At(2), rpm: 0, duty: 100, false, false);

        Assert.False(fan.IsLocked);
        Assert.True(fan.UserSaysNotPump);
    }

    [Fact]
    public void No_se_desbloquea_lo_que_gira_como_una_bomba()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), rpm: 4079, duty: 27, false, false);

        string? error = fan.UnlockPump(rpm: 4079);

        Assert.NotNull(error);
        Assert.Contains("4079", error);
        Assert.True(fan.IsLocked);
    }

    [Fact]
    public void Desbloqueado_vuelve_a_bloquearse_si_gira_como_una_bomba()
    {
        var fan = new FanChannelLogic("c", knownPump: true);
        Assert.Null(fan.UnlockPump(rpm: 900));

        fan.Evaluate(At(0), rpm: 3200, duty: 50, false, false);

        Assert.True(fan.IsLocked);
        Assert.True(fan.PumpJustDetected);
    }

    [Fact]
    public void Marcado_como_no_bomba_al_arrancar_no_se_bloquea_por_estar_al_100()
    {
        var fan = new FanChannelLogic("c", notPump: true);

        fan.Evaluate(At(0), rpm: null, duty: 100, false, false);

        Assert.False(fan.IsLocked);
    }

    [Fact]
    public void Datos_guardados_conservan_los_que_no_son_bomba()
    {
        var data = new FanServiceData { NotPumpControlIds = ["a", "a", " ", "b"] };

        data.Normalize();

        Assert.Equal(["a", "b"], data.NotPumpControlIds);
    }

    [Fact]
    public void Un_canal_bloqueado_sin_lectura_ni_giro_no_se_llama_bomba()
    {
        // Fan #7 de la placa de referencia: conector vacío que la BIOS deja al 100 %.
        var fan = new FanChannelLogic("c", knownPump: true);
        fan.Evaluate(At(0), rpm: 0, duty: 100, false, false);

        Assert.True(fan.IsLocked);
        Assert.Contains("sin lectura", fan.LockReason);
        Assert.DoesNotContain("refrigeración líquida", fan.LockReason);
    }

    [Fact]
    public void Una_bomba_conocida_que_gira_sigue_llamandose_bomba()
    {
        var fan = new FanChannelLogic("c", knownPump: true);
        fan.Evaluate(At(0), rpm: 0, duty: 100, false, false);
        fan.Evaluate(At(2), rpm: 4079, duty: 27, false, false);

        Assert.Contains("refrigeración líquida", fan.LockReason);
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

public class FanAutoModeTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void Auto_sigue_la_curva_del_modo_general()
    {
        var fan = new FanChannelLogic("c");

        Assert.Equal(FanDecision.Set(45), fan.Evaluate(At(0), 800, 31, false, false, autoDuty: 45));
        Assert.Equal(45f, fan.Target);
    }

    [Fact]
    public void Auto_sube_en_el_acto_y_baja_poco_a_poco()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), 800, 31, false, false, autoDuty: 40);

        Assert.Equal(FanDecision.Set(80), fan.Evaluate(At(2), 800, 40, false, false, autoDuty: 80));
        Assert.Equal(FanDecision.Set(77), fan.Evaluate(At(4), 1500, 80, false, false, autoDuty: 40));
        Assert.Equal(FanDecision.Set(74), fan.Evaluate(At(6), 1500, 77, false, false, autoDuty: 40));
    }

    [Fact]
    public void Modo_general_en_BIOS_devuelve_los_Auto_a_la_BIOS()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), 800, 31, false, false, autoDuty: 50);

        Assert.Equal(FanDecision.Default, fan.Evaluate(At(2), 800, 50, false, false, autoDuty: null));
        Assert.Equal(FanMode.Auto, fan.Mode);
    }

    [Fact]
    public void Auto_sin_temperatura_se_pausa_y_vuelve_cuando_hay_lectura()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), 800, 31, false, false, autoDuty: 50);

        Assert.Equal(FanDecision.Default, fan.Evaluate(At(2), 800, 50, false, sensorsLost: true, autoDuty: 50));
        Assert.Equal(FanMode.Auto, fan.Mode);
        Assert.NotNull(fan.Warning);

        Assert.Equal(FanDecision.Set(50), fan.Evaluate(At(4), 800, 31, false, false, autoDuty: 50));
        Assert.Null(fan.Warning);
    }

    [Fact]
    public void Auto_parado_vuelve_a_la_BIOS()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(At(0), 600, 31, false, false, autoDuty: 30);
        fan.Evaluate(At(2), 0, 30, false, false, autoDuty: 30);

        Assert.Equal(FanDecision.Default, fan.Evaluate(At(9), 0, 30, false, false, autoDuty: 30));
        Assert.Equal(FanMode.Bios, fan.Mode);
    }

    [Fact]
    public void Manual_ignora_el_modo_general()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(70);

        Assert.Equal(FanDecision.Set(70), fan.Evaluate(At(0), 800, 31, false, false, autoDuty: 35));
    }

    [Fact]
    public void BIOS_ignora_el_modo_general()
    {
        var fan = new FanChannelLogic("c");
        fan.SetBios();

        Assert.Equal(FanDecision.None, fan.Evaluate(At(0), 800, 31, false, false, autoDuty: 90));
    }

    [Fact]
    public void Restaurar_un_canal_bloqueado_lo_deja_en_BIOS()
    {
        var fan = new FanChannelLogic("c", knownPump: true);
        fan.Restore(FanMode.Manual, 50);

        Assert.Equal(FanMode.Bios, fan.Mode);
    }

    [Fact]
    public void Restaurar_aplica_el_modo_guardado()
    {
        var fan = new FanChannelLogic("c");
        fan.Restore(FanMode.Manual, 5);

        Assert.Equal(FanMode.Manual, fan.Mode);
        Assert.Equal(FanLimits.MinDuty, fan.ManualDuty);
    }
}

public class FanCurveTests
{
    [Fact]
    public void BIOS_no_tiene_curva() =>
        Assert.Null(FanCurves.DutyFor(FanPreset.Bios, 60));

    [Fact]
    public void Maximo_es_siempre_100() =>
        Assert.Equal(100f, FanCurves.DutyFor(FanPreset.Max, null));

    [Fact]
    public void Sin_temperatura_no_hay_porcentaje() =>
        Assert.Null(FanCurves.DutyFor(FanPreset.Balanced, null));

    [Theory]
    [InlineData(FanPreset.Silent, 20f, 30f)]
    [InlineData(FanPreset.Silent, 50f, 35f)]
    [InlineData(FanPreset.Silent, 95f, 100f)]
    [InlineData(FanPreset.Balanced, 45f, 43f)]   // 35 + (50-35)·(45-35)/(55-35) = 42,5 → 43
    [InlineData(FanPreset.Balanced, 85f, 100f)]
    [InlineData(FanPreset.Performance, 25f, 50f)]
    [InlineData(FanPreset.Performance, 75f, 100f)]
    public void Interpola_entre_puntos(FanPreset preset, float temp, float expected) =>
        Assert.Equal(expected, FanCurves.DutyFor(preset, temp));

    [Theory]
    [InlineData(FanPreset.Silent)]
    [InlineData(FanPreset.Balanced)]
    [InlineData(FanPreset.Performance)]
    public void Las_curvas_nunca_bajan_al_subir_la_temperatura_y_respetan_el_minimo(FanPreset preset)
    {
        float previous = 0;
        for (int t = 0; t <= 110; t++)
        {
            float duty = FanCurves.DutyFor(preset, t)!.Value;
            Assert.True(duty >= previous, $"{preset} baja a {t} °C");
            Assert.True(duty >= FanLimits.MinDuty);
            previous = duty;
        }
        Assert.Equal(100f, previous);
    }

    [Fact]
    public void La_referencia_es_la_temperatura_mas_alta()
    {
        Assert.Equal(42f, FanCurves.SourceTemperature(26, 42));
        Assert.Equal(26f, FanCurves.SourceTemperature(26, null));
        Assert.Null(FanCurves.SourceTemperature(null, null));
    }

    [Fact]
    public void Los_datos_guardados_se_limpian()
    {
        var data = new FanServiceData
        {
            Preset = (FanPreset)99,
            Channels = new()
            {
                ["a"] = new FanChannelConfig(FanMode.Manual, 5),
                ["b"] = new FanChannelConfig((FanMode)42, 50),
                [""] = new FanChannelConfig(FanMode.Auto, 50),
            },
        };
        data.Normalize();

        Assert.Equal(FanPreset.Bios, data.Preset);
        Assert.Equal(new[] { "a" }, data.Channels.Keys);
        Assert.Equal(FanLimits.MinDuty, data.Channels["a"].ManualDuty);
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

public class FanCustomCurveTests
{
    [Fact]
    public void Curva_valida_se_limpia()
    {
        var clean = FanCurves.Validate([new(30.4f, 10), new(60, 55.5f), new(90, 120)], out var error);

        Assert.Null(error);
        Assert.Equal(new FanCurvePoint[] { new(30, 20), new(60, 56), new(90, 100) }, clean!);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void Numero_de_puntos_fuera_de_rango(int count)
    {
        var points = Enumerable.Range(0, count).Select(i => new FanCurvePoint(20 + i * 10, 50)).ToArray();

        Assert.Null(FanCurves.Validate(points, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Temperaturas_desordenadas_o_repetidas_se_rechazan()
    {
        Assert.Null(FanCurves.Validate([new(50, 40), new(40, 60)], out _));
        Assert.Null(FanCurves.Validate([new(50, 40), new(50, 60)], out _));
        Assert.Null(FanCurves.Validate([new(50, 40), new(150, 60)], out _));
        Assert.Null(FanCurves.Validate([new(float.NaN, 40), new(60, 60)], out _));
    }

    [Fact]
    public void La_curva_propia_se_interpola()
    {
        FanCurvePoint[] curve = [new(40, 30), new(80, 90)];

        Assert.Equal(30f, FanCurves.DutyFor(curve, 20));
        Assert.Equal(60f, FanCurves.DutyFor(curve, 60));
        Assert.Equal(90f, FanCurves.DutyFor(curve, 95));
        Assert.Null(FanCurves.DutyFor(curve, null));
    }

    [Fact]
    public void Personalizado_empieza_como_Equilibrado()
    {
        foreach (var t in new float[] { 30, 50, 70, 90 })
            Assert.Equal(FanCurves.DutyFor(FanPreset.Balanced, t), FanCurves.DutyFor(FanCurves.DefaultCustom(), t));
    }

    [Theory]
    [InlineData(FanTempSource.Cpu, false, 30f)]
    [InlineData(FanTempSource.Gpu, false, 45f)]
    [InlineData(FanTempSource.Max, true, 45f)]
    [InlineData(FanTempSource.Auto, false, 45f)] // ventilador de la placa: la más alta
    [InlineData(FanTempSource.Auto, true, 45f)]  // ventilador de la gráfica: la GPU
    public void Temperatura_que_sigue_cada_curva(FanTempSource source, bool gpuFan, float expected) =>
        Assert.Equal(expected, FanCurves.Temperature(source, gpuFan, cpu: 30, gpu: 45));

    [Fact]
    public void Segun_el_ventilador_la_grafica_sigue_a_la_GPU_aunque_la_CPU_este_mas_caliente()
    {
        Assert.Equal(40f, FanCurves.Temperature(FanTempSource.Auto, isGpuFan: true, cpu: 70, gpu: 40));
        Assert.Equal(70f, FanCurves.Temperature(FanTempSource.Auto, isGpuFan: false, cpu: 70, gpu: 40));
    }

    [Fact]
    public void Grupos_rotos_se_reparan()
    {
        var data = new FanServiceData { Groups = new() { ["a"] = "a", ["b"] = "c", ["c"] = "d" } };
        data.Normalize();

        Assert.Equal(new[] { "c" }, data.Groups.Keys); // «a» consigo mismo y «b» encadenado se descartan
    }
}

public class FanGroupRulesTests
{
    private static readonly Dictionary<string, FanGroupCandidate> Channels = new()
    {
        ["fan2"] = new("fan2", "placa", false),
        ["fan3"] = new("fan3", "placa", false),
        ["fan5"] = new("fan5", "placa", false),
        ["bomba"] = new("bomba", "placa", true),
        ["gpu1"] = new("gpu1", "gpu", false),
        ["gpu2"] = new("gpu2", "gpu", false),
    };

    [Fact]
    public void Union_valida() =>
        Assert.Null(FanGroupRules.Validate("fan3", "fan2", new Dictionary<string, string>(), Channels));

    [Fact]
    public void Los_de_la_grafica_tambien_se_pueden_unir() =>
        Assert.Null(FanGroupRules.Validate("gpu2", "gpu1", new Dictionary<string, string>(), Channels));

    [Theory]
    [InlineData("fan3", "fan3")]
    [InlineData("fan3", "bomba")]
    [InlineData("bomba", "fan2")]
    [InlineData("gpu1", "fan2")]
    [InlineData("fan3", "nada")]
    public void Uniones_no_validas(string member, string leader) =>
        Assert.NotNull(FanGroupRules.Validate(member, leader, new Dictionary<string, string>(), Channels));

    [Fact]
    public void Solo_un_nivel()
    {
        var groups = new Dictionary<string, string> { ["fan3"] = "fan2" };

        Assert.NotNull(FanGroupRules.Validate("fan5", "fan3", groups, Channels)); // fan3 ya está unido
        Assert.NotNull(FanGroupRules.Validate("fan2", "fan5", groups, Channels)); // fan2 manda en un grupo
        Assert.Null(FanGroupRules.Validate("fan5", "fan2", groups, Channels));    // otro más al mismo líder
    }
}

public class FanChannelExtrasTests
{
    [Fact]
    public void Sabe_si_ha_girado_alguna_vez()
    {
        var fan = new FanChannelLogic("c");
        fan.Evaluate(DateTimeOffset.UnixEpoch, 0, 31, false, false);
        Assert.False(fan.EverSpun);

        fan.Evaluate(DateTimeOffset.UnixEpoch, 800, 31, false, false);
        Assert.True(fan.EverSpun);
    }

    [Fact]
    public void Forzar_BIOS_deja_aviso()
    {
        var fan = new FanChannelLogic("c");
        fan.TrySetManual(50);
        fan.ForceBios("otro del grupo se paró");

        Assert.Equal(FanMode.Bios, fan.Mode);
        Assert.Equal("otro del grupo se paró", fan.Warning);
    }
}

public class FanCurveLibraryTests
{
    [Fact]
    public void Hay_cuatro_curvas_de_serie()
    {
        Assert.Equal(new[] { "silent", "balanced", "performance", "max" }, FanCurves.BuiltIns.Select(c => c.Id));
        Assert.All(FanCurves.BuiltIns, c => Assert.True(c.BuiltIn));
        Assert.Equal(100f, FanCurves.DutyFor(FanCurves.BuiltInCurve("max")!.Points, 25));
    }

    [Fact]
    public void Migra_el_modo_fijo_anterior()
    {
        var data = new FanServiceData { Preset = FanPreset.Silent };
        data.Normalize();

        Assert.Equal("silent", data.ActiveCurveId);
        Assert.Equal(FanPreset.Bios, data.Preset);
    }

    [Fact]
    public void Migra_el_Personalizado_anterior_como_curva_del_usuario()
    {
        var data = new FanServiceData { Preset = FanPreset.Custom, BoardCurve = [new(40, 30), new(80, 90)] };
        data.Normalize();

        var curve = data.FindCurve(data.ActiveCurveId)!;
        Assert.Equal("Personalizada", curve.Name);
        Assert.Equal(new FanCurvePoint[] { new(40, 30), new(80, 90) }, curve.Points);
        Assert.Null(data.BoardCurve);

        data.Normalize(); // una segunda vez no duplica nada
        Assert.Single(data.Curves);
    }

    [Fact]
    public void Curvas_del_usuario_invalidas_o_repetidas_se_descartan()
    {
        var good = new FanCurveDef("u1", "  Alta  ", FanTempSource.Cpu, [new(30, 50), new(70, 100)]);
        var data = new FanServiceData
        {
            Curves =
            [
                good,
                good with { Name = "repetida" },
                new("u2", "rota", FanTempSource.Gpu, [new(30, 50)]),
                new("silent", "pisa una de serie", FanTempSource.Auto, [new(30, 50), new(70, 100)]),
                new("u3", "", (FanTempSource)9, [new(30, 50), new(70, 100)]),
            ],
        };
        data.Normalize();

        Assert.Equal(new[] { "u1", "u3" }, data.Curves.Select(c => c.Id));
        Assert.Equal("Alta", data.Curves[0].Name);
        Assert.Equal("Curva", data.Curves[1].Name);
        Assert.Equal(FanTempSource.Auto, data.Curves[1].Source);
    }

    [Fact]
    public void Un_canal_con_una_curva_borrada_vuelve_al_modo_general()
    {
        var data = new FanServiceData
        {
            ActiveCurveId = "no-existe",
            Channels = new()
            {
                ["a"] = new FanChannelConfig(FanMode.Curve, 60, "borrada"),
                ["b"] = new FanChannelConfig(FanMode.Curve, 60, "performance"),
            },
        };
        data.Normalize();

        Assert.Null(data.ActiveCurveId);
        Assert.Equal(FanMode.Auto, data.Channels["a"].Mode);
        Assert.Equal("performance", data.Channels["b"].CurveId);
    }

    [Fact]
    public void Se_guarda_y_se_lee_en_JSON()
    {
        var data = new FanServiceData
        {
            ActiveCurveId = "u1",
            Curves = [new("u1", "Baja", FanTempSource.Max, [new(30, 30), new(80, 70)])],
            Channels = new() { ["a"] = new FanChannelConfig(FanMode.Curve, 60, "u1") },
        };
        string json = System.Text.Json.JsonSerializer.Serialize(data, Aethervents.Core.Json.SettingsJson.Default.FanServiceData);
        var back = System.Text.Json.JsonSerializer.Deserialize(json, Aethervents.Core.Json.SettingsJson.Default.FanServiceData)!;
        back.Normalize();

        Assert.Equal("u1", back.ActiveCurveId);
        Assert.Equal("Baja", back.Curves.Single().Name);
        Assert.Equal("u1", back.Channels["a"].CurveId);
    }

    [Fact]
    public void Modo_curva_sigue_su_curva_como_Auto()
    {
        var fan = new FanChannelLogic("c");
        Assert.NotNull(fan.TrySetMode(FanMode.Curve));          // sin curva no vale
        Assert.Null(fan.TrySetMode(FanMode.Curve, curveId: "u1"));

        Assert.Equal("u1", fan.CurveId);
        Assert.True(fan.FollowsCurve);
        Assert.Equal(FanDecision.Set(55), fan.Evaluate(DateTimeOffset.UnixEpoch, 800, 31, false, false, autoDuty: 55));

        fan.TrySetMode(FanMode.Manual, 40);
        Assert.Null(fan.CurveId);
    }
}
