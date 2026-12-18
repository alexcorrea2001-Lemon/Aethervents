using System.Globalization;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

/// <summary>D1/D2: historial de 7 días en disco y exportar a CSV.</summary>
public sealed class LongHistoryTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "aethervents-historial-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static SensorSnapshot Snap(DateTimeOffset at, params (string Id, SensorKind Kind, float? Value)[] sensors) =>
        new(at, 2000, [], sensors.Select(s => new SensorReading(s.Id, 0, s.Id, s.Kind, s.Value)).ToArray());

    private static MinuteRecord Minute(DateTimeOffset at, params (string Id, float Avg, float Max)[] values) =>
        new(at, values.ToDictionary(v => v.Id, v => new MinuteValue(v.Avg, v.Max)));

    // ---------- Resumen por minuto ----------

    [Fact]
    public void Al_empezar_un_minuto_nuevo_sale_el_resumen_del_anterior()
    {
        var aggregator = new MinuteAggregator();

        Assert.Null(aggregator.Add(Snap(T0.AddSeconds(10), ("cpu", SensorKind.Temperature, 40))));
        Assert.Null(aggregator.Add(Snap(T0.AddSeconds(40), ("cpu", SensorKind.Temperature, 50))));
        var record = aggregator.Add(Snap(T0.AddSeconds(65), ("cpu", SensorKind.Temperature, 60)));

        Assert.NotNull(record);
        Assert.Equal(T0, record.MinuteUtc);
        Assert.Equal(45, record.Values["cpu"].Avg);
        Assert.Equal(50, record.Values["cpu"].Max);
    }

    [Fact]
    public void Solo_se_guardan_temperaturas_ventiladores_cargas_y_consumos()
    {
        var aggregator = new MinuteAggregator();
        aggregator.Add(Snap(T0, ("t", SensorKind.Temperature, 40), ("f", SensorKind.Fan, 900), ("c", SensorKind.Control, 50),
            ("l", SensorKind.Load, 10), ("p", SensorKind.Power, 65), ("mhz", SensorKind.Clock, 4800), ("v", SensorKind.Voltage, 1.2f),
            ("sin", SensorKind.Temperature, null)));

        var record = aggregator.Add(Snap(T0.AddMinutes(1)))!;

        Assert.Equal(["c", "f", "l", "p", "t"], record.Values.Keys.Order().ToArray());
    }

    // ---------- Archivo en disco ----------

    [Fact]
    public void Lo_guardado_se_lee_por_tramos()
    {
        var store = new HistoryStore(_folder);
        store.Append(Minute(T0, ("cpu", 40, 44)));
        store.Append(Minute(T0.AddMinutes(1), ("cpu", 50, 58)));
        store.Append(Minute(T0.AddMinutes(2), ("cpu", 60, 61), ("gpu", 30, 31)));

        var history = store.Query(["cpu", "gpu"], T0, T0.AddMinutes(3), bucketSeconds: 60);

        Assert.Equal(60_000, history.IntervalMs);
        Assert.Equal(T0.AddMinutes(3), history.EndUtc);
        Assert.Equal(new float?[] { 40, 50, 60 }, history.Series[0].Values);
        Assert.Equal(new float?[] { 44, 58, 61 }, history.Series[0].Max);
        Assert.Equal(new float?[] { null, null, 30 }, history.Series[1].Values);
    }

    [Fact]
    public void Los_tramos_largos_hacen_la_media_y_guardan_el_pico()
    {
        var store = new HistoryStore(_folder);
        for (int i = 0; i < 4; i++)
            store.Append(Minute(T0.AddMinutes(i), ("cpu", 40 + i * 10, 45 + i * 10)));

        var history = store.Query(["cpu"], T0, T0.AddMinutes(4), bucketSeconds: 120);

        Assert.Equal(new float?[] { 45, 65 }, history.Series[0].Values);
        Assert.Equal(new float?[] { 55, 75 }, history.Series[0].Max);
    }

    [Fact]
    public void Se_sigue_leyendo_al_reiniciar_el_servicio_y_al_cambiar_de_dia()
    {
        var late = new DateTimeOffset(2026, 12, 18, 23, 59, 0, TimeSpan.Zero);
        new HistoryStore(_folder).Append(Minute(late, ("cpu", 40, 40)));
        var reopened = new HistoryStore(_folder);
        reopened.Append(Minute(late.AddMinutes(1), ("gpu", 30, 30), ("cpu", 41, 41)));

        var history = new HistoryStore(_folder).Query(["cpu", "gpu"], late, late.AddMinutes(2), 60);

        Assert.Equal(new float?[] { 40, 41 }, history.Series[0].Values);
        Assert.Equal(new float?[] { null, 30 }, history.Series[1].Values);
    }

    [Fact]
    public void Un_archivo_cortado_por_un_apagon_no_pierde_lo_anterior()
    {
        var store = new HistoryStore(_folder);
        store.Append(Minute(T0, ("cpu", 40, 40)));
        string file = Directory.GetFiles(_folder).Single();
        File.AppendAllText(file, "basura");

        var reopened = new HistoryStore(_folder);
        reopened.Append(Minute(T0.AddMinutes(1), ("cpu", 50, 50)));
        var history = reopened.Query(["cpu"], T0, T0.AddMinutes(2), 60);

        Assert.Equal(new float?[] { 40, 50 }, history.Series[0].Values);
    }

    [Fact]
    public void Se_borran_los_dias_que_pasan_del_limite()
    {
        var store = new HistoryStore(_folder);
        store.Append(Minute(T0.AddDays(-10), ("cpu", 40, 40)));
        store.Append(Minute(T0.AddDays(-3), ("cpu", 41, 41)));
        store.Append(Minute(T0, ("cpu", 42, 42)));

        store.Prune(T0, retentionDays: 7);

        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Theory]
    [InlineData(3600, 60)]
    [InlineData(86400, 300)]
    [InlineData(604800, 1800)]
    public void Cada_rango_tiene_un_tramo_que_cabe_en_la_grafica(int range, int bucket)
    {
        Assert.Equal(bucket, HistoryStore.BucketSeconds(range));
    }

    [Theory]
    [InlineData(0, "Ahora")]
    [InlineData(45, "Hace 45 s")]
    [InlineData(125, "Hace 2 min 05 s")]
    [InlineData(7260, "Hace 2 h 01 min")]
    [InlineData(180000, "Hace 2 d 2 h")]
    public void El_tiempo_de_la_grafica_se_lee_facil_tambien_en_dias(int seconds, string text)
    {
        Assert.Equal(text, TimeAgo.Text(seconds));
    }

    // ---------- CSV ----------

    [Fact]
    public void El_csv_se_abre_bien_en_un_excel_en_espanol()
    {
        var history = new SensorHistory(T0.AddMinutes(2), 60_000,
        [
            new SensorSeries("cpu", [45.5f, null], [50f, null]),
        ]);

        string csv = HistoryCsv.Build(history, ["Procesador (°C)"], CultureInfo.GetCultureInfo("es-ES"), TimeZoneInfo.Utc);

        string[] lines = csv.TrimEnd().Split("\r\n");
        Assert.Equal("Fecha y hora;Procesador (°C);Procesador (°C) máx.", lines[0]);
        Assert.Equal("2026-12-18 10:00;45,5;50", lines[1]);
        Assert.Equal("2026-12-18 10:01;;", lines[2]);
    }

    [Fact]
    public void Un_nombre_con_el_separador_va_entre_comillas()
    {
        var history = new SensorHistory(T0, 2000, [new SensorSeries("x", [1f])]);

        string csv = HistoryCsv.Build(history, ["Uno; \"dos\""], CultureInfo.GetCultureInfo("es-ES"), TimeZoneInfo.Utc);

        Assert.StartsWith("Fecha y hora;\"Uno; \"\"dos\"\"\"", csv);
    }
}
