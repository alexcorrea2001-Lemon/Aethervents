using System.Text.Json;
using Aethervents.Core.Diagnostics;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;

namespace Aethervents.Core.Tests;

public class ProcessUsageTests
{
    private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    [Fact]
    public void Percent_reparte_entre_los_nucleos()
    {
        Assert.Equal(5, CpuMeter.Percent(S(1), S(10), 2), 3);
    }

    [Fact]
    public void Percent_sin_tiempo_o_con_reloj_hacia_atras_es_cero()
    {
        Assert.Equal(0, CpuMeter.Percent(S(0), S(0), 4));
        Assert.Equal(0, CpuMeter.Percent(S(1), S(-1), 4));
        Assert.Equal(0, CpuMeter.Percent(S(-1), S(1), 4));
        Assert.Equal(0, CpuMeter.Percent(S(1), S(1), 0));
    }

    [Fact]
    public void Percent_no_pasa_de_cien()
    {
        Assert.Equal(100, CpuMeter.Percent(S(100), S(1), 2));
    }

    [Fact]
    public void CpuMeter_empieza_en_cero_y_luego_mide_la_diferencia()
    {
        var meter = new CpuMeter();
        Assert.Equal(0, meter.Sample(S(10), S(100), 4));
        Assert.Equal(25, meter.Sample(S(12), S(102), 4), 3);
    }

    [Fact]
    public void PrivateWorkingSetMb_da_un_valor_en_windows_y_null_fuera()
    {
        double? mb = ProcessUsage.PrivateWorkingSetMb();
        if (OperatingSystem.IsWindows())
            Assert.True(mb > 0);
        else
            Assert.Null(mb);
    }

    [Fact]
    public void ServiceStatus_con_consumo_ida_y_vuelta()
    {
        var status = new ServiceStatus("0.1.0", DateTimeOffset.UnixEpoch, true, null, MemoryMb: 31.5, CpuPercent: 0.4);
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(status, AetherventsJson.Default.ServiceStatus), AetherventsJson.Default.ServiceStatus)!;
        Assert.Equal(31.5, back.MemoryMb);
        Assert.Equal(0.4, back.CpuPercent);

        var old = new ServiceStatus("0.1.0", DateTimeOffset.UnixEpoch, true);
        Assert.Null(old.MemoryMb);
        Assert.Null(old.CpuPercent);
    }
}

public class DiagnosticReportTests
{
    [Fact]
    public void Apunta_cuanto_tardo_en_encontrar_el_hardware()
    {
        var service = new ServiceStatus("1.1.0", DateTimeOffset.UnixEpoch, true, CoreHardwareSeconds: 1.24, AllHardwareSeconds: 5.8);
        var input = new DiagnosticInput("1.1.0", "Windows 11", service, null, null, null, null, null);

        string text = DiagnosticReport.Build(input);

        Assert.Contains("Arranque del hardware: procesador y gráfica en 1.2 s, todo en 5.8 s", text);
    }

    [Fact]
    public void Sin_tiempos_de_arranque_no_pone_la_linea()
    {
        var input = new DiagnosticInput("1.1.0", "Windows 11", new ServiceStatus("1.1.0", DateTimeOffset.UnixEpoch, true), null, null, null, null, null);

        Assert.DoesNotContain("Arranque del hardware", DiagnosticReport.Build(input));
    }

    private static DiagnosticInput Empty => new("0.1.0", "Windows 11 (10.0.26100)", null, null, null, null, null, null);

    [Fact]
    public void Con_el_servicio_parado_se_genera_y_lo_dice()
    {
        string text = DiagnosticReport.Build(Empty);

        Assert.Contains("Aethervents 0.1.0", text);
        Assert.Contains("Windows 11 (10.0.26100)", text);
        Assert.Contains("Servicio: no responde", text);
    }

    [Fact]
    public void Un_conector_sin_ventilador_se_marca_en_el_diagnostico()
    {
        var fans = new Fans.FanStatus(true, null, false, false,
        [
            new("c1", "f1", "Caja", Fans.FanMode.Auto, 60, 29, 574, EverSpun: true),
            new("c2", "f2", "Fan #1", Fans.FanMode.Auto, 60, 32, 0, EverSpun: false),
        ]);
        var input = new DiagnosticInput("0.1.0", "Windows 11", null, null, fans, null, null, null);

        string[] lines = DiagnosticReport.Build(input).Split('\n');

        Assert.Contains(lines, l => l.Contains("Fan #1") && l.Contains("sin ventilador"));
        Assert.DoesNotContain(lines, l => l.Contains("Caja") && l.Contains("sin ventilador"));
    }

    [Fact]
    public void Incluye_hardware_ventiladores_luces_y_consumo_sin_separador_de_miles()
    {
        var sensors = new Sensors.SensorSnapshot(DateTimeOffset.UnixEpoch, 1000,
            [new("cpu", "12th Gen Intel Core i5-12600KF", Sensors.HardwareKind.Cpu), new("gpu", "NVIDIA GeForce RTX 3070", Sensors.HardwareKind.Gpu)], []);
        var fans = new Fans.FanStatus(true, null, false, false,
        [
            new("c1", "f1", "Caja", Fans.FanMode.Auto, 60, 29, 574, Target: 31, ChipId: "nct6798"),
            new("c2", "f2", "Fan #6", Fans.FanMode.Auto, 60, 31, 4066, LockReason: "Bomba"),
            new("c3", "f3", "Ñandú «raro»", Fans.FanMode.Manual, 40, 40, 0),
        ], ActiveCurveId: "curva2");
        var lighting = new Lighting.LightingStatus(true, null,
            [new("k1", "ASUS TUF GAMING B660-PLUS WIFI D4", "Placa base", 3, 30, true, true, Mode: Lighting.LightingMode.Temperature, HardwareModes: ["Rainbow", "Breathing"])],
            new Lighting.LightingSettings(), ServerName: "OpenRGB 0.9");
        var input = new DiagnosticInput("0.1.0", "Windows 11", new Ipc.ServiceStatus("0.1.0", DateTimeOffset.UnixEpoch, true, null, 31.5, 0.42),
            sensors, fans, lighting, 88.2, 1.5);

        string text = DiagnosticReport.Build(input);
        string[] lines = text.Split('\n');

        Assert.Contains("12th Gen Intel Core i5-12600KF", text);
        Assert.Contains("NVIDIA GeForce RTX 3070", text);
        Assert.Contains("4066 RPM", text);
        Assert.DoesNotContain("4.066", text);
        Assert.Single(lines, l => l.Contains("Caja"));
        Assert.Contains(lines, l => l.Contains("Caja") && l.Contains("29 %") && l.Contains("objetivo 31 %") && l.Contains("nct6798"));
        Assert.Contains(lines, l => l.Contains("Fan #6") && l.Contains("Bomba"));
        Assert.Single(lines, l => l.Contains("Ñandú «raro»"));
        Assert.Contains("ASUS TUF GAMING B660-PLUS WIFI D4", text);
        Assert.Contains("Rainbow, Breathing", text);
        Assert.Contains("OpenRGB 0.9", text);
        Assert.Contains("31.5 MB", text);
        Assert.Contains("88.2 MB", text);
    }
}
