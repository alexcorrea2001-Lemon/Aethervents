using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

/// <summary>Fallos encontrados en la revisión general del 22/12/2026.</summary>
public sealed class ReviewFixesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "aethervents-rev-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static MinuteRecord Minute(DateTimeOffset at, params (string Id, float Value)[] values) =>
        new(at, values.ToDictionary(v => v.Id, v => new MinuteValue(v.Value, v.Value)));

    private static SensorSnapshot Snap(DateTimeOffset at, float value) =>
        new(at, 2000, [], [new SensorReading("cpu", 0, "cpu", SensorKind.Temperature, value)]);

    // ---------- Protección por calor ----------

    [Fact]
    public void Perder_la_lectura_de_la_CPU_no_quita_la_proteccion_por_calor()
    {
        var guard = new ThermalGuard();
        guard.Update(T0, 95, 50);
        guard.Update(T0.AddSeconds(2), null, 50);
        Assert.True(guard.Override);
        guard.Update(T0.AddSeconds(4), 70, 50);
        Assert.False(guard.Override);
    }

    [Fact]
    public void Perder_la_lectura_de_la_GPU_un_momento_no_quita_la_proteccion_por_calor()
    {
        var guard = new ThermalGuard();
        guard.Update(T0, 50, 90);
        guard.Update(T0.AddSeconds(2), 50, null);
        Assert.True(guard.Override);
        guard.Update(T0.AddSeconds(20), 50, null); // ya no hay gráfica que mirar
        Assert.False(guard.Override);
    }

    // ---------- Historial en disco ----------

    [Fact]
    public void Un_archivo_ocupado_por_otro_programa_no_se_borra()
    {
        new HistoryStore(_folder).Append(Minute(T0, ("cpu", 40)));
        string file = Directory.GetFiles(_folder).Single();
        var reopened = new HistoryStore(_folder);
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Delete))
            Assert.ThrowsAny<IOException>(() => reopened.Append(Minute(T0.AddMinutes(1), ("cpu", 50))));

        reopened.Append(Minute(T0.AddMinutes(2), ("cpu", 60)));
        var history = reopened.Query(["cpu"], T0, T0.AddMinutes(3), 60);
        Assert.Equal(new float?[] { 40, null, 60 }, history.Series[0].Values);
    }

    [Fact]
    public void Si_falla_una_escritura_los_sensores_nuevos_no_se_pierden_el_resto_del_dia()
    {
        var store = new HistoryStore(_folder);
        store.Append(Minute(T0, ("cpu", 40)));
        string file = Directory.GetFiles(_folder).Single();
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => store.Append(Minute(T0.AddMinutes(1), ("cpu", 50), ("gpu", 30))));

        store.Append(Minute(T0.AddMinutes(2), ("cpu", 60), ("gpu", 31)));
        var history = store.Query(["gpu"], T0, T0.AddMinutes(3), 60);
        Assert.Equal(new float?[] { null, null, 31 }, history.Series[0].Values);
    }

    [Fact]
    public void Si_el_reloj_se_atrasa_mucho_el_historial_sigue_guardando()
    {
        var aggregator = new MinuteAggregator();
        aggregator.Add(Snap(T0, 40));
        var before = aggregator.Add(Snap(T0.AddHours(-3), 50));
        var after = aggregator.Add(Snap(T0.AddHours(-3).AddMinutes(1), 60));

        Assert.Equal(T0, before!.MinuteUtc);
        Assert.Equal(T0.AddHours(-3), after!.MinuteUtc);
        Assert.Equal(50, after.Values["cpu"].Avg);
    }

    // ---------- Gráfica con más de 8 sensores ----------

    [Fact]
    public void El_historial_de_muchos_sensores_se_junta_en_uno()
    {
        var a = new SensorHistory(T0, 2000, [new SensorSeries("a", [1f])]);
        var b = new SensorHistory(T0.AddSeconds(2), 2000, [new SensorSeries("b", [2f])]);
        var all = HistoryMerge.Join([a, b]);
        Assert.Equal(["a", "b"], all!.Series.Select(s => s.SensorId).ToArray());
        Assert.Equal(T0.AddSeconds(2), all.EndUtc);
        Assert.Null(HistoryMerge.Join([]));
    }

    // ---------- Ventiladores que existen ----------

    [Fact]
    public void Un_ventilador_parado_que_giro_antes_de_abrir_la_app_existe()
    {
        var presence = new FanPresence();
        presence.Observe("/lpc/x/0/fan/2", 0f, max: 800f);
        Assert.True(presence.HasFan("/lpc/x/0/fan/2"));
    }
}
