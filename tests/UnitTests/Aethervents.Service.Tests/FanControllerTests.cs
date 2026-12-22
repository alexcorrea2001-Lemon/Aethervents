using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aethervents.Service.Tests;

/// <summary>Un canal de ventilador falso: guarda lo que se le escribe y se comporta como el chip.</summary>
internal sealed class FakePort(string controlId, string name, string chipType = "SuperIO", string chipId = "/lpc/nct6798d") : IFanPort
{
    public string ControlId => controlId;
    public string Name => name;
    public string ChipId => chipId;
    public string ChipType => chipType;
    public float? Duty { get; set; } = 40;
    public string? FanId { get; set; } = controlId.Replace("control", "fan");
    public string? FanName => FanId is null ? null : name;
    public float? Rpm { get; set; } = 900;
    public List<float> Writes { get; } = [];
    public int Defaults { get; private set; }
    public bool FailWrites { get; set; }

    public void SetSoftware(float duty)
    {
        if (FailWrites)
            throw new IOException("El chip no responde.");
        Writes.Add(duty);
        Duty = duty;
    }

    public void SetDefault() => Defaults++;
}

/// <summary>B1: cómo aplica el servicio las reglas de seguridad a cada canal.</summary>
public sealed class FanControllerTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "aethervents-fans-" + Guid.NewGuid().ToString("N") + ".json");
    private DateTimeOffset _now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private readonly List<string> _activity = [];

    public void Dispose()
    {
        if (File.Exists(_file))
            File.Delete(_file);
    }

    private FanController NewController(params IFanPort[] ports)
    {
        var store = new JsonSettingsStore<FanServiceData>(_file, SettingsJson.Default.FanServiceData, d => d.Normalize());
        var controller = new FanController(NullLogger.Instance, _activity.Add, store, () => _now);
        controller.Discover(ports);
        return controller;
    }

    private static SensorSnapshot Temps(float cpu = 50) => new(DateTimeOffset.UtcNow, 2000,
        [new HardwareInfo("/cpu", "Procesador", HardwareKind.Cpu)],
        [new SensorReading("/cpu/temperature/0", 0, "CPU Package", SensorKind.Temperature, cpu)]);

    private void Tick(FanController controller, int times = 1, float cpu = 50, int seconds = 2)
    {
        for (int i = 0; i < times; i++)
        {
            controller.Tick(Temps(cpu));
            _now = _now.AddSeconds(seconds);
        }
    }

    private static FanChannelInfo Info(FanController controller, string id) =>
        controller.GetStatus().Channels.Single(c => c.ControlId == id);

    [Fact]
    public void Una_bomba_detectada_por_sus_RPM_se_protege_y_se_recuerda_al_reiniciar()
    {
        var pump = new FakePort("/lpc/nct6798d/control/5", "Fan #6") { Rpm = 4000 };
        var controller = NewController(pump);

        Tick(controller);

        Assert.NotNull(Info(controller, pump.ControlId).LockReason);
        Assert.Contains(_activity, a => a.Contains("bomba"));

        // Al reiniciar el servicio está protegida desde el principio, aunque todavía no haya leído sus RPM.
        var again = new FakePort(pump.ControlId, "Fan #6") { Rpm = null, FanId = null };
        var restarted = NewController(again);
        Assert.NotNull(Info(restarted, again.ControlId).LockReason);
    }

    [Fact]
    public void A_una_bomba_nunca_se_le_escribe_un_porcentaje()
    {
        var pump = new FakePort("/lpc/nct6798d/control/5", "Fan #6") { Rpm = 4000 };
        var controller = NewController(pump);

        Tick(controller, times: 5);
        controller.SetMode(new FanSetRequest(pump.ControlId, FanMode.Manual, 30));
        Tick(controller, times: 5, cpu: 95);

        Assert.Empty(pump.Writes);
    }

    [Fact]
    public void En_manual_se_escribe_el_porcentaje_pedido()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(fan);

        Assert.Null(controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 50)));
        Tick(controller);

        Assert.Equal([50f], fan.Writes);
    }

    [Fact]
    public void Nunca_se_escribe_por_debajo_del_minimo()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(fan);

        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 5));
        Tick(controller);

        Assert.All(fan.Writes, w => Assert.True(w >= FanLimits.MinDuty));
    }

    [Fact]
    public void Con_mucho_calor_un_ventilador_en_manual_sube_al_100()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(fan);
        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 40));

        Tick(controller, cpu: 95);

        Assert.Equal(100f, fan.Writes[^1]);
    }

    [Fact]
    public void Un_ventilador_que_se_para_vuelve_a_la_BIOS_a_los_6_segundos()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(fan);
        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 25));
        Tick(controller);

        fan.Rpm = 0;
        Tick(controller, times: 5, seconds: 2);

        var info = Info(controller, fan.ControlId);
        Assert.Equal(FanMode.Bios, info.Mode);
        Assert.NotNull(info.Warning);
        Assert.True(fan.Defaults > 0);
        Assert.Contains(_activity, a => a.Contains("Fan #2"));
    }

    [Fact]
    public void Si_falla_la_escritura_se_devuelve_a_la_BIOS()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2") { FailWrites = true };
        var controller = NewController(fan);
        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 50));

        Tick(controller);

        Assert.True(fan.Defaults > 0);
    }

    [Fact]
    public void Al_parar_el_servicio_todo_lo_controlado_vuelve_a_la_BIOS()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(fan);
        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 50));
        Tick(controller);

        controller.Shutdown();

        Assert.True(fan.Defaults > 0);
    }

    [Fact]
    public void Un_canal_desbloqueado_que_vuelve_a_girar_como_una_bomba_se_protege_otra_vez()
    {
        var port = new FakePort("/lpc/nct6798d/control/5", "Fan #6") { Rpm = 4000 };
        var controller = NewController(port);
        Tick(controller);

        port.Rpm = 0;
        Assert.Null(controller.UnlockPump(new FanUnlockPumpRequest(port.ControlId)));
        Assert.Null(Info(controller, port.ControlId).LockReason);

        port.Rpm = 4000;
        Tick(controller);

        Assert.NotNull(Info(controller, port.ControlId).LockReason);
    }

    [Fact]
    public void Una_grafica_no_se_toma_por_bomba_aunque_gire_rapido()
    {
        var gpu = new FakePort("/gpu-amd/0/control/1", "GPU Fan", chipType: "GpuAmd", chipId: "/gpu-amd/0") { Rpm = 3200 };
        var controller = NewController(gpu);

        Tick(controller);

        Assert.Null(Info(controller, gpu.ControlId).LockReason);
    }

    [Fact]
    public void Un_canal_sin_RPM_no_se_puede_poner_en_manual()
    {
        var fan = new FakePort("/lpc/nct6798d/control/3", "Fan #4") { FanId = null, Rpm = null };
        var controller = NewController(fan);

        Assert.NotNull(controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 50)));
        Tick(controller);
        Assert.Empty(fan.Writes);
    }

    [Fact]
    public void Lo_elegido_en_cada_canal_se_recupera_al_reiniciar()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(fan);
        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 70));

        var restarted = NewController(new FakePort(fan.ControlId, "Fan #2"));

        var info = Info(restarted, fan.ControlId);
        Assert.Equal(FanMode.Manual, info.Mode);
        Assert.Equal(70f, info.ManualDuty);
    }

    /// <summary>Si la lectura del hardware deja de funcionar, no se puede seguir una temperatura de hace un minuto.</summary>
    [Fact]
    public void Con_una_lectura_vieja_los_ventiladores_vuelven_a_la_BIOS()
    {
        var port = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(port);
        controller.SetActiveCurve(new FanActiveCurveRequest("balanced"));
        var old = Temps() with { TakenAtUtc = _now };

        controller.Tick(old);
        Assert.NotEmpty(port.Writes);
        Assert.Equal(0, port.Defaults);

        _now = _now.AddSeconds(5);
        controller.Tick(old); // un fallo suelto no cambia nada
        Assert.Equal(0, port.Defaults);

        _now = _now.AddSeconds(60);
        controller.Tick(old);
        Assert.Equal(1, port.Defaults);
    }

    [Fact]
    public void Una_curva_usada_en_una_mezcla_no_se_puede_borrar()
    {
        var controller = NewController(new FakePort("/lpc/nct6798d/control/1", "Fan #2"));
        FanCurvePoint[] line = [new(20, 20), new(100, 100)];
        Assert.Null(controller.SaveCurve(new FanCurveSaveRequest(new FanCurveDef("", "Mía", FanTempSource.Cpu, line)), out var id));
        Assert.Null(controller.SaveCurve(new FanCurveSaveRequest(new FanCurveDef("", "Mezcla", FanTempSource.Auto, line, MixIds: [id!, "balanced"])), out var mix));

        Assert.Contains("Mezcla", controller.DeleteCurve(new FanCurveDeleteRequest(id!)));
        Assert.Null(controller.DeleteCurve(new FanCurveDeleteRequest(mix!)));
        Assert.Null(controller.DeleteCurve(new FanCurveDeleteRequest(id!)));
    }

    [Fact]
    public void Con_espera_un_pico_no_acelera_el_ventilador()
    {
        var port = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var controller = NewController(port);
        controller.SaveCurve(new FanCurveSaveRequest(new FanCurveDef("", "Tranquila", FanTempSource.Cpu,
            [new(20, 20), new(100, 100)], Rise: FanRiseDelay.Long)), out var id);
        controller.SetMode(new FanSetRequest(port.ControlId, FanMode.Curve, null, id));

        Tick(controller, times: 3, cpu: 40);
        Tick(controller, times: 2, cpu: 70);
        Assert.Equal(40, port.Writes[^1]);
        Tick(controller, times: 6, cpu: 70);
        Assert.Equal(70, port.Writes[^1]);
    }

    [Fact]
    public void Deshacer_devuelve_la_curva_y_los_ventiladores_que_la_seguian()
    {
        var a = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var b = new FakePort("/lpc/nct6798d/control/2", "Fan #3");
        var controller = NewController(a, b);
        FanCurvePoint[] line = [new(20, 20), new(100, 100)];
        controller.SaveCurve(new FanCurveSaveRequest(new FanCurveDef("", "Mía", FanTempSource.Cpu, line, Margin: 5)), out var id);
        controller.SaveCurve(new FanCurveSaveRequest(new FanCurveDef("", "Otra", FanTempSource.Cpu, line)), out _);
        controller.SetActiveCurve(new FanActiveCurveRequest(id));
        controller.SetMode(new FanSetRequest(a.ControlId, FanMode.Curve, null, id));
        controller.SetMode(new FanSetRequest(b.ControlId, FanMode.Curve, null, id));

        Assert.Null(controller.DeleteCurve(new FanCurveDeleteRequest(id!)));
        controller.SetMode(new FanSetRequest(b.ControlId, FanMode.Manual, 50)); // cambiado después: no se toca
        Assert.Null(controller.RestoreCurve(new FanCurveDeleteRequest(id!)));

        var status = controller.GetStatus();
        Assert.Equal(id, status.ActiveCurveId);
        Assert.Equal(["Mía", "Otra"], status.Curves!.Where(c => !c.BuiltIn).Select(c => c.Name).ToArray());
        Assert.Equal(5, status.Curves!.Single(c => c.Id == id).Margin);
        Assert.Equal((FanMode.Curve, id), (status.Channels[0].Mode, status.Channels[0].CurveId));
        Assert.Equal(FanMode.Manual, status.Channels[1].Mode);
        Assert.NotNull(controller.RestoreCurve(new FanCurveDeleteRequest(id!))); // solo una vez
    }

    [Fact]
    public void Recuperar_una_copia_devuelve_curvas_y_modos_sin_tocar_las_bombas()
    {
        var fan = new FakePort("/lpc/nct6798d/control/1", "Fan #2");
        var pump = new FakePort("/lpc/nct6798d/control/5", "Fan #6") { Rpm = 4000 };
        var controller = NewController(fan, pump);
        Tick(controller); // la bomba se reconoce por sus RPM
        FanCurvePoint[] line = [new(20, 20), new(100, 100)];
        controller.SaveCurve(new FanCurveSaveRequest(new FanCurveDef("", "Mía", FanTempSource.Cpu, line)), out var id);
        controller.SetActiveCurve(new FanActiveCurveRequest("silent"));
        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Curve, null, id));

        var copy = controller.GetBackup();
        Assert.Empty(copy.PumpControlIds);
        Assert.Empty(copy.NotPumpControlIds);

        controller.SetMode(new FanSetRequest(fan.ControlId, FanMode.Manual, 80));
        controller.DeleteCurve(new FanCurveDeleteRequest(id!));
        controller.SetActiveCurve(new FanActiveCurveRequest(null));

        // Una copia retocada no puede desproteger ni mover la bomba.
        copy.NotPumpControlIds.Add(pump.ControlId);
        copy.Channels[pump.ControlId] = new FanChannelConfig(FanMode.Manual, 20, null);
        controller.RestoreBackup(copy);
        int writes = pump.Writes.Count;
        Tick(controller, times: 3);

        Assert.Equal("silent", controller.GetStatus().ActiveCurveId);
        Assert.Equal((FanMode.Curve, id), (Info(controller, fan.ControlId).Mode, Info(controller, fan.ControlId).CurveId));
        Assert.NotNull(Info(controller, pump.ControlId).LockReason);
        Assert.Equal(FanMode.Bios, Info(controller, pump.ControlId).Mode);
        Assert.Equal(writes, pump.Writes.Count);

        // Y sigue igual al reiniciar el servicio.
        var again = NewController(fan, pump);
        Assert.NotNull(Info(again, pump.ControlId).LockReason);
        Assert.Equal(FanMode.Curve, Info(again, fan.ControlId).Mode);
    }
}
