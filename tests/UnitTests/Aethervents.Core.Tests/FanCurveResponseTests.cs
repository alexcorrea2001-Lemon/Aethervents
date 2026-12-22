using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

/// <summary>B3: cómo responde una curva a la temperatura (esperar al subir, margen al bajar).</summary>
public class CurveResponseTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;
    private static readonly FanCurveDef Curve = new("u1", "Mía", FanTempSource.Max, [new(20, 20), new(100, 100)]);

    /// <summary>Una lectura cada 2 s; devuelve la temperatura que sigue la curva tras la última.</summary>
    private static float? Run(FanCurveDef curve, params float?[] temps)
    {
        var response = new CurveResponse();
        float? result = null;
        for (int i = 0; i < temps.Length; i++)
            result = response.Follow(T0.AddSeconds(i * 2), temps[i], curve);
        return result;
    }

    [Fact]
    public void De_serie_sigue_la_temperatura_al_momento()
    {
        Assert.Equal(70, Run(Curve, 40, 70));
        Assert.Equal(40, Run(Curve, 40, 70, 40));
    }

    [Fact]
    public void Un_pico_corto_no_sube_los_ventiladores()
    {
        var slow = Curve with { Rise = FanRiseDelay.Long };
        Assert.Equal(40, Run(slow, 40, 40, 70, 70));
        Assert.Equal(40, Run(slow, 40, 40, 70, 40, 70));
    }

    [Fact]
    public void Si_el_calor_dura_mas_que_la_espera_sube()
    {
        Assert.Equal(70, Run(Curve with { Rise = FanRiseDelay.Short }, 40, 70, 70, 70));
        Assert.Equal(70, Run(Curve with { Rise = FanRiseDelay.Long }, 40, 70, 70, 70, 70, 70, 70));
    }

    [Fact]
    public void Con_mucho_calor_no_se_espera()
    {
        Assert.Equal(85, Run(Curve with { Rise = FanRiseDelay.Long }, 40, 85));
    }

    [Fact]
    public void La_primera_lectura_vale_sin_esperar()
    {
        Assert.Equal(60, Run(Curve with { Rise = FanRiseDelay.Long }, 60));
    }

    [Fact]
    public void Con_margen_no_baja_hasta_que_se_enfria_de_verdad()
    {
        var margin = Curve with { Margin = 5 };
        Assert.Equal(60, Run(margin, 60, 57));
        Assert.Equal(60, Run(margin, 60, 56, 58));
        Assert.Equal(55, Run(margin, 60, 55));
    }

    [Fact]
    public void Sin_temperatura_se_olvida_lo_anterior()
    {
        Assert.Null(Run(Curve with { Margin = 5 }, 60, null));
        Assert.Equal(57, Run(Curve with { Margin = 5 }, 60, null, 57));
    }

    [Theory]
    [InlineData(FanFallSpeed.Fast, 10f)]
    [InlineData(FanFallSpeed.Normal, 3f)]
    [InlineData(FanFallSpeed.Slow, 1f)]
    public void La_bajada_va_a_la_velocidad_elegida(FanFallSpeed fall, float step)
    {
        Assert.Equal(step, FanCurves.FallStep(fall));
        var logic = new FanChannelLogic("c");
        logic.Evaluate(T0, 900, 80, false, false, 80, FanCurves.FallStep(fall));
        Assert.Equal(80 - step, logic.Evaluate(T0.AddSeconds(2), 900, 80, false, false, 40, FanCurves.FallStep(fall)) is { Action: FanAction.SetSoftware } d ? d.Duty : logic.Target);
    }
}

/// <summary>B3: más fuentes de temperatura y curvas mezcla.</summary>
public class CurveFollowerTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;
    private static readonly FanCurvePoint[] Line = [new(20, 20), new(100, 100)];

    private static SensorSnapshot Snapshot(float? cpu, float? gpu, float? water = null, float? disk = null)
    {
        var sensors = new List<SensorReading>
        {
            new("/cpu/t", 0, "CPU Package", SensorKind.Temperature, cpu),
            new("/gpu/t", 1, "GPU Core", SensorKind.Temperature, gpu),
            new("/aio/t", 2, "Liquid", SensorKind.Temperature, water),
            new("/d1/t", 3, "Temperature", SensorKind.Temperature, disk),
            new("/d2/t", 4, "Temperature", SensorKind.Temperature, 30),
        };
        return new(T0, 2000,
            [new("/cpu", "CPU", HardwareKind.Cpu), new("/gpu", "GPU", HardwareKind.Gpu), new("/aio", "AIO", HardwareKind.Cooler),
             new("/d1", "Disco 1", HardwareKind.Storage), new("/d2", "Disco 2", HardwareKind.Storage)], [.. sensors]);
    }

    private static (float? Duty, string? Warning) Duty(FanCurveDef curve, SensorSnapshot snapshot, params FanCurveDef[] library)
    {
        var follower = new CurveFollower();
        var duty = follower.Duty(T0, curve, id => library.FirstOrDefault(c => c.Id == id), FanTemperatures.From(snapshot), isGpuFan: false);
        return (duty, follower.Warning);
    }

    [Fact]
    public void Sigue_el_sensor_elegido()
    {
        var curve = new FanCurveDef("w", "Agua", FanTempSource.Sensor, Line, SensorId: "/aio/t");
        Assert.Equal((35f, null), Duty(curve, Snapshot(70, 50, water: 35)));
    }

    [Fact]
    public void Sigue_el_disco_mas_caliente()
    {
        var curve = new FanCurveDef("d", "Discos", FanTempSource.Disk, Line);
        Assert.Equal((48f, null), Duty(curve, Snapshot(70, 50, disk: 48)));
    }

    [Fact]
    public void Si_el_sensor_elegido_desaparece_usa_la_mas_alta_y_avisa()
    {
        var curve = new FanCurveDef("w", "Agua", FanTempSource.Sensor, Line, SensorId: "/aio/t");
        var (duty, warning) = Duty(curve, Snapshot(70, 50, water: null));
        Assert.Equal(70, duty);
        Assert.Contains("Agua", warning);
    }

    [Fact]
    public void Sin_ninguna_temperatura_manda_la_BIOS()
    {
        var curve = new FanCurveDef("w", "Agua", FanTempSource.Sensor, Line, SensorId: "/aio/t");
        Assert.Null(Duty(curve, Snapshot(null, null)).Duty);
    }

    [Fact]
    public void La_mezcla_toma_la_velocidad_mas_alta()
    {
        var cpu = new FanCurveDef("c", "CPU", FanTempSource.Cpu, Line);
        var gpu = new FanCurveDef("g", "GPU", FanTempSource.Gpu, Line);
        var mix = new FanCurveDef("m", "Mezcla", FanTempSource.Auto, Line, MixIds: ["c", "g"]);
        Assert.Equal(66, Duty(mix, Snapshot(50, 66), cpu, gpu).Duty);
        Assert.Equal(71, Duty(mix, Snapshot(71, 66), cpu, gpu).Duty);
        Assert.Equal(71, Duty(mix, Snapshot(71, null), cpu, gpu).Duty);
    }

    // ---------- Validación y guardado ----------

    [Fact]
    public void Una_mezcla_necesita_dos_o_tres_curvas_que_no_sean_mezclas()
    {
        var a = new FanCurveDef("a", "A", FanTempSource.Cpu, Line);
        var mix = new FanCurveDef("m", "Mezcla", FanTempSource.Auto, Line, MixIds: ["a", "balanced"]);
        FanCurveDef[] all = [.. FanCurves.BuiltIns, a, mix];

        Assert.Null(FanCurves.MixError(mix, all));
        Assert.NotNull(FanCurves.MixError(mix with { MixIds = ["a"] }, all));
        Assert.NotNull(FanCurves.MixError(mix with { MixIds = ["a", "a"] }, all));
        Assert.NotNull(FanCurves.MixError(mix with { MixIds = ["a", "no-existe"] }, all));
        Assert.NotNull(FanCurves.MixError(mix with { Id = "m2", MixIds = ["a", "m"] }, all));
        Assert.NotNull(FanCurves.MixError(mix with { MixIds = ["a", "silent", "balanced", "max"] }, all));
        // «A» se usa en una mezcla: no puede convertirse en otra.
        Assert.NotNull(FanCurves.MixError(a with { MixIds = ["silent", "balanced"] }, all));
        Assert.Null(FanCurves.MixError(a, all));
    }

    [Fact]
    public void Los_ajustes_nuevos_se_guardan_y_los_archivos_antiguos_siguen_valiendo()
    {
        var data = new FanServiceData
        {
            Curves =
            [
                new("u1", "Agua", FanTempSource.Sensor, Line, Rise: FanRiseDelay.Long, Fall: FanFallSpeed.Slow, Margin: 5, SensorId: "/aio/t"),
                new("m", "Mezcla", FanTempSource.Auto, Line, MixIds: ["u1", "balanced"]),
                new("rota", "Rota", FanTempSource.Auto, Line, MixIds: ["u1", "borrada"]),
                new("sin", "Sin sensor", FanTempSource.Sensor, Line, Margin: 99),
            ],
        };
        data.Normalize();
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(data, SettingsJson.Default.FanServiceData), SettingsJson.Default.FanServiceData)!;
        back.Normalize();

        var u1 = back.FindCurve("u1")!;
        Assert.Equal((FanRiseDelay.Long, FanFallSpeed.Slow, 5f, "/aio/t"), (u1.Rise, u1.Fall, u1.Margin, u1.SensorId));
        Assert.Equal(["u1", "balanced"], back.FindCurve("m")!.MixIds!);
        Assert.False(back.FindCurve("rota")!.IsMix);
        Assert.Equal(FanTempSource.Auto, back.FindCurve("sin")!.Source);
        Assert.Equal(FanCurves.MaxMargin, back.FindCurve("sin")!.Margin);

        var old = JsonSerializer.Deserialize("""{"curves":[{"id":"u9","name":"Vieja","source":"Cpu","points":[{"temp":30,"duty":30},{"temp":80,"duty":100}],"builtIn":false}]}""",
            SettingsJson.Default.FanServiceData)!;
        old.Normalize();
        var vieja = Assert.Single(old.Curves);
        Assert.Equal((FanRiseDelay.None, FanFallSpeed.Normal, 0f, false), (vieja.Rise, vieja.Fall, vieja.Margin, vieja.IsMix));
    }

    [Fact]
    public void El_resumen_de_Avanzado_dice_como_responde_la_curva()
    {
        var curve = new FanCurveDef("u", "U", FanTempSource.Cpu, Line);
        Assert.Equal("Sube al momento · baja normal", FanCurves.ResponseSummary(curve));
        Assert.Equal("Sube tras 10 s · baja lento · margen de 5 °C",
            FanCurves.ResponseSummary(curve with { Rise = FanRiseDelay.Long, Fall = FanFallSpeed.Slow, Margin = 5 }));
        Assert.Equal("Baja rápido", FanCurves.ResponseSummary(curve with { Fall = FanFallSpeed.Fast, MixIds = ["a", "b"] }));
    }
}
