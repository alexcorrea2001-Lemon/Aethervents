using System.Text.Json;
using Aethervents.Core.Json;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

public class SensorRulesTests
{
    [Theory]
    [InlineData(7f)]     // sonda sin conectar en la placa de referencia
    [InlineData(-12f)]
    [InlineData(126f)]
    [InlineData(float.NaN)]
    public void Temperaturas_imposibles_se_descartan(float value) =>
        Assert.Null(SensorRules.Sanitize(SensorKind.Temperature, value));

    [Fact]
    public void Temperatura_normal_se_redondea_a_un_decimal() =>
        Assert.Equal(45.7f, SensorRules.Sanitize(SensorKind.Temperature, 45.6789f));

    [Fact]
    public void Voltaje_conserva_tres_decimales() =>
        Assert.Equal(1.235f, SensorRules.Sanitize(SensorKind.Voltage, 1.23456f));

    [Fact]
    public void Ventilador_parado_es_una_lectura_valida() =>
        Assert.Equal(0f, SensorRules.Sanitize(SensorKind.Fan, 0f));

    [Fact]
    public void Sin_lectura_sigue_sin_lectura() =>
        Assert.Null(SensorRules.Sanitize(SensorKind.Load, null));

    [Theory]
    [InlineData("E-Core #1 Distance to TjMax")]
    [InlineData("P-Core #6 Distance to TjMax")]
    [InlineData("Warning Temperature")]
    [InlineData("Critical Temperature")]
    public void Valores_de_referencia_no_son_temperaturas(string name) =>
        Assert.True(SensorRules.IsReferenceValue(SensorKind.Temperature, name));

    [Theory]
    [InlineData("CPU Package")]
    [InlineData("Composite Temperature")]
    [InlineData("Temperature #1")]
    [InlineData("GPU Hot Spot")]
    public void Las_temperaturas_reales_se_conservan(string name) =>
        Assert.False(SensorRules.IsReferenceValue(SensorKind.Temperature, name));

    [Fact]
    public void Solo_las_temperaturas_pueden_ser_valores_de_referencia() =>
        Assert.False(SensorRules.IsReferenceValue(SensorKind.Load, "Critical Temperature"));

    [Theory]
    [InlineData(60f, HardwareKind.Cpu, TemperatureLevel.Normal)]
    [InlineData(75f, HardwareKind.Cpu, TemperatureLevel.Warm)]
    [InlineData(90f, HardwareKind.Gpu, TemperatureLevel.Hot)]
    [InlineData(60f, HardwareKind.Storage, TemperatureLevel.Warm)]
    public void Niveles_de_temperatura(float celsius, HardwareKind hw, TemperatureLevel expected) =>
        Assert.Equal(expected, SensorRules.LevelOf(celsius, hw));
}

public class SensorHistoryTests
{
    private static SensorSnapshot Snap(int second, int intervalMs, params (string Id, float? Value)[] values) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(second), intervalMs, [new HardwareInfo("/cpu", "CPU", HardwareKind.Cpu)],
            values.Select(v => new SensorReading(v.Id, 0, v.Id, SensorKind.Temperature, v.Value)).ToArray());

    [Fact]
    public void Devuelve_los_valores_en_orden_y_respeta_la_ventana()
    {
        var buffer = new SensorHistoryBuffer(TimeSpan.FromSeconds(20)); // 10 puntos a 2 s
        for (int i = 0; i < 15; i++)
            buffer.Add(Snap(i * 2, 2000, ("t", i)));

        var history = buffer.Get(new SensorHistoryRequest(["t"], 600));

        Assert.Equal(2000, history.IntervalMs);
        Assert.Equal(Enumerable.Range(5, 10).Select(i => (float?)i), history.Series[0].Values);
    }

    [Fact]
    public void Pide_solo_los_ultimos_segundos()
    {
        var buffer = new SensorHistoryBuffer(TimeSpan.FromMinutes(10));
        for (int i = 0; i < 30; i++)
            buffer.Add(Snap(i, 1000, ("t", i)));

        var values = buffer.Get(new SensorHistoryRequest(["t"], 10)).Series[0].Values;

        Assert.Equal(10, values.Length);
        Assert.Equal(29f, values[^1]);
    }

    [Fact]
    public void Sensor_ausente_deja_hueco()
    {
        var buffer = new SensorHistoryBuffer(TimeSpan.FromMinutes(1));
        buffer.Add(Snap(0, 2000, ("a", 1), ("b", 2)));
        buffer.Add(Snap(2, 2000, ("a", 3)));

        var b = buffer.Get(new SensorHistoryRequest(["b"], 60)).Series[0].Values;

        Assert.Equal(new float?[] { 2f, null }, b);
    }

    [Fact]
    public void Cambiar_el_intervalo_reinicia_el_historial()
    {
        var buffer = new SensorHistoryBuffer(TimeSpan.FromMinutes(1));
        buffer.Add(Snap(0, 2000, ("a", 1)));
        buffer.Add(Snap(2, 1000, ("a", 2)));

        Assert.Equal(1, buffer.Count);
    }

    [Fact]
    public void Limita_los_sensores_por_peticion_y_tolera_los_desconocidos()
    {
        var buffer = new SensorHistoryBuffer(TimeSpan.FromMinutes(1));
        buffer.Add(Snap(0, 2000, ("a", 1)));

        var ids = Enumerable.Range(0, 20).Select(i => $"x{i}").Append("a").ToArray();
        var history = buffer.Get(new SensorHistoryRequest(ids, 60));

        Assert.Equal(SensorHistoryBuffer.MaxSensorsPerRequest, history.Series.Length);
        Assert.All(history.Series, s => Assert.Equal(new float?[] { null }, s.Values));
    }
}

public class SensorSummaryTests
{
    private static SensorSnapshot ReferencePc() => new(
        DateTimeOffset.UtcNow, 2000,
        [
            new("/intelcpu/0", "Intel Core i5-12600KF", HardwareKind.Cpu),
            new("/gpu-nvidia/0", "NVIDIA GeForce RTX 3070", HardwareKind.Gpu),
            new("/vram", "Virtual Memory", HardwareKind.Memory),
            new("/ram", "Total Memory", HardwareKind.Memory),
            new("/memory/dimm/0", "Corsair - CMK16GX4M2E3200C16 (#0)", HardwareKind.Memory),
            new("/motherboard", "ASUS TUF GAMING B660-PLUS WIFI D4", HardwareKind.Motherboard),
            new("/lpc/nct6798d/0", "Nuvoton NCT6798D", HardwareKind.SuperIo, Parent: 5),
            new("/nvme/0", "Samsung SSD 970 EVO Plus", HardwareKind.Storage),
        ],
        [
            new("/intelcpu/0/temperature/0", 0, "Core Max", SensorKind.Temperature, 50),
            new("/intelcpu/0/temperature/1", 0, "CPU Package", SensorKind.Temperature, 52),
            new("/intelcpu/0/load/0", 0, "CPU Total", SensorKind.Load, 12.5f),
            new("/intelcpu/0/power/0", 0, "CPU Package", SensorKind.Power, 30),
            new("/intelcpu/0/clock/1", 0, "Core #1", SensorKind.Clock, 4500),
            new("/intelcpu/0/clock/2", 0, "Core #2", SensorKind.Clock, 4900),
            new("/gpu-nvidia/0/temperature/0", 1, "GPU Core", SensorKind.Temperature, 45),
            new("/gpu-nvidia/0/temperature/2", 1, "GPU Hot Spot", SensorKind.Temperature, 55),
            new("/gpu-nvidia/0/fan/1", 1, "GPU Fan 1", SensorKind.Fan, 0),
            new("/vram/data/0", 2, "Memory Used", SensorKind.Data, 6.1f),
            new("/vram/data/1", 2, "Memory Available", SensorKind.Data, 27.8f),
            new("/vram/load/0", 2, "Memory", SensorKind.Load, 18f),
            new("/ram/data/0", 3, "Memory Used", SensorKind.Data, 5.9f),
            new("/ram/data/1", 3, "Memory Available", SensorKind.Data, 26f),
            new("/ram/load/0", 3, "Memory", SensorKind.Load, 18.5f),
            new("/memory/dimm/0/data/0", 4, "Capacity", SensorKind.Data, 8f),
            new("/lpc/nct6798d/0/fan/1", 6, "Fan #2", SensorKind.Fan, 900),
            new("/lpc/nct6798d/0/fan/4", 6, "Fan #5", SensorKind.Fan, 4150),
            new("/lpc/nct6798d/0/fan/6", 6, "Fan #7", SensorKind.Fan, null),
            new("/nvme/0/temperature/0", 7, "Composite Temperature", SensorKind.Temperature, 41),
        ]);

    [Fact]
    public void Elige_los_sensores_clave()
    {
        var summary = SensorSummary.From(ReferencePc());

        Assert.Equal(52f, summary.Cpu!.Temperature!.Value);   // CPU Package antes que Core Max
        Assert.Equal(4900f, summary.Cpu.Clock!.Value);        // el núcleo más rápido
        Assert.Equal(55f, summary.Gpu!.HotSpot!.Value);
        // Memoria física, no la virtual (que sumaba 33,9 GB y marcaba un 18 % distinto de la carga real).
        Assert.Equal(31.9f, summary.Memory!.TotalGb!.Value, 0.01f);
        Assert.Equal(5.9f, summary.Memory.Used!.Value);
        Assert.Equal(18.5f, summary.Memory.Load!.Value);
        Assert.Equal(41f, summary.Drives.Single().Temperature!.Value);
    }

    [Fact]
    public void Lista_ventiladores_con_lectura_y_marca_los_de_la_grafica()
    {
        var fans = SensorSummary.From(ReferencePc()).Fans;

        Assert.Equal(new[] { "GPU · GPU Fan 1", "Fan #2", "Fan #5" }, fans.Select(f => f.Label));
    }

    [Fact]
    public void Sin_Total_Memory_usa_otra_memoria_que_no_sea_la_virtual()
    {
        var snapshot = new SensorSnapshot(DateTimeOffset.UtcNow, 2000,
            [new("/v", "Virtual Memory", HardwareKind.Memory), new("/p", "Memory", HardwareKind.Memory)],
            [
                new("/v/d/0", 0, "Memory Used", SensorKind.Data, 9f),
                new("/p/d/0", 1, "Memory Used", SensorKind.Data, 5f),
            ]);

        Assert.Equal(5f, SensorSummary.From(snapshot).Memory!.Used!.Value);
    }

    [Fact]
    public void Solo_memoria_virtual_no_se_muestra_como_si_fuera_la_fisica()
    {
        var snapshot = new SensorSnapshot(DateTimeOffset.UtcNow, 2000,
            [new("/v", "Virtual Memory", HardwareKind.Memory)],
            [new("/v/d/0", 0, "Memory Used", SensorKind.Data, 9f)]);

        Assert.Null(SensorSummary.From(snapshot).Memory);
    }

    [Fact]
    public void Equipo_sin_datos_no_falla()
    {
        var summary = SensorSummary.From(SensorSnapshot.Empty);

        Assert.Null(summary.Cpu);
        Assert.Empty(summary.Fans);
    }

    [Fact]
    public void La_instantanea_cabe_en_un_mensaje_IPC()
    {
        // 250 sensores con identificadores largos: el tamaño real de un equipo grande.
        var hw = new[] { new HardwareInfo("/lpc/nct6798d/0", "Nuvoton NCT6798D", HardwareKind.SuperIo) };
        var sensors = Enumerable.Range(0, 250)
            .Select(i => new SensorReading($"/lpc/nct6798d/0/temperature/{i}", 0, $"Temperature #{i}",
                SensorKind.Temperature, 45.5f, 30.1f, 80.9f))
            .ToArray();

        var json = JsonSerializer.SerializeToUtf8Bytes(
            new SensorSnapshot(DateTimeOffset.UtcNow, 2000, hw, sensors), AetherventsJson.Default.SensorSnapshot);

        Assert.True(json.Length < Ipc.IpcProtocol.MaxMessageBytes / 4, $"{json.Length} bytes");
    }
}
