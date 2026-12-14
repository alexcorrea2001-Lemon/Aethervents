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
