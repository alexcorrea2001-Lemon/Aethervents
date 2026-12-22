using System.Text;
using System.Text.Json;
using Aethervents.Core.Alerts;
using Aethervents.Core.Backup;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

/// <summary>M2: copia de los ajustes en un archivo.</summary>
public class SettingsBackupTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 18, 0, 0, TimeSpan.Zero);

    private static SettingsBackup Sample()
    {
        var sensors = new SensorPreferences();
        sensors.Names["/fan/1"] = "Caja";
        var lights = new LightingSettings { Enabled = true };
        lights.SaveLedProfile("placa", "Navidad", new() { [0] = "#FF0000" });
        var fans = new FanServiceData
        {
            ActiveCurveId = "u1",
            Curves = [new("u1", "Mía", FanTempSource.Cpu, [new(20, 20), new(100, 100)], Margin: 5)],
        };
        fans.Channels["c1"] = new FanChannelConfig(FanMode.Curve, 60, "u1");
        return SettingsBackup.Create("1.8.0", T0, new UiSettings { AccentColor = "#22C55E", OpenRgbPath = @"C:\OpenRGB\OpenRGB.exe" }, sensors,
            new ServiceBackup(new ServiceSettings { SensorIntervalMs = 3000 }, fans, lights));
    }

    [Fact]
    public void Lo_guardado_se_recupera_igual()
    {
        var back = SettingsBackup.Parse(Sample().ToJson(), out var error);
        Assert.Null(error);
        Assert.Equal("#22C55E", back!.Ui!.AccentColor);
        Assert.Equal("Caja", back.Sensors!.Names["/fan/1"]);
        Assert.Equal(3000, back.Service!.Settings!.SensorIntervalMs);
        Assert.Equal("u1", back.Service.Fans!.ActiveCurveId);
        Assert.Equal(5, back.Service.Fans.Curves.Single().Margin);
        Assert.Equal("Navidad", back.Service.Lighting!.LedProfilesFor("placa").Single().Name);
        Assert.Equal(T0, back.CreatedAt);
    }

    /// <summary>La ruta apunta a un programa que la app abre: nunca se toma de un archivo que puede venir de otra persona.</summary>
    [Fact]
    public void La_ruta_de_OpenRGB_no_viaja_en_la_copia()
    {
        Assert.DoesNotContain("OpenRGB.exe", Sample().ToJson());
        var tampered = Sample().ToJson().Replace("\"openRgbPath\": null", "\"openRgbPath\": \"C:\\\\malo.exe\"");
        Assert.Contains("malo.exe", tampered);
        Assert.Null(SettingsBackup.Parse(tampered, out _)!.Ui!.OpenRgbPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hola")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"kind\":\"otra-cosa\",\"format\":1}")]
    public void Un_archivo_que_no_es_una_copia_se_rechaza(string json)
    {
        Assert.Null(SettingsBackup.Parse(json, out var error));
        Assert.Contains("copia", error);
    }

    [Fact]
    public void Una_copia_de_una_version_mas_nueva_se_rechaza_con_su_motivo()
    {
        var json = Sample().ToJson().Replace("\"format\": 1", "\"format\": 99");
        Assert.Null(SettingsBackup.Parse(json, out var error));
        Assert.Contains("más nueva", error);
    }

    [Fact]
    public void Una_copia_hecha_sin_servicio_vale_para_lo_demas()
    {
        var json = SettingsBackup.Create("1.8.0", T0, new UiSettings(), new SensorPreferences(), null).ToJson();
        var back = SettingsBackup.Parse(json, out _);
        Assert.NotNull(back!.Ui);
        Assert.Null(back.Service);
    }
}

/// <summary>E2 y M3: la pregunta ligera de la bandeja y el texto del icono.</summary>
public class TrayWatchTests
{
    private static readonly SensorSnapshot Snapshot = new(DateTimeOffset.UnixEpoch, 2000,
        [new("/cpu", "CPU", HardwareKind.Cpu), new("/gpu", "GPU", HardwareKind.Gpu)],
        [new("/cpu/t", 0, "CPU Package", SensorKind.Temperature, 48.4f), new("/gpu/t", 1, "GPU Core", SensorKind.Temperature, 62)]);

    private static readonly FanStatus Fans = new(true, null, false, false,
        [new("c1", "f1", "Fan #2", FanMode.Auto, 60, 30, 720, EverSpun: true),
         new("c6", "f6", "Fan #6", FanMode.Bios, 60, 29, 4054, LockReason: "Bomba", EverSpun: true)],
        Curves: [.. FanCurves.BuiltIns]);

    [Fact]
    public void Trae_solo_lo_que_miran_los_avisos()
    {
        var watch = WatchStatus.From(Snapshot, Fans);
        Assert.Equal((48.4f, 62f), (watch.Cpu, watch.Gpu));
        Assert.Equal([false, true], watch.Fans.Select(f => f.IsPump).ToArray());
        int bytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(watch, AetherventsJson.Default.WatchStatus));
        Assert.InRange(bytes, 1, 600);
    }

    [Fact]
    public void Sin_lectura_todavia_no_falla()
    {
        var watch = WatchStatus.From(null, FanStatus.Unavailable("x"));
        Assert.Null(watch.Cpu);
        Assert.Empty(watch.Fans);
    }

    [Fact]
    public void El_icono_enseña_temperaturas_y_bomba()
    {
        Assert.Equal("Aethervents\nProcesador 48 °C · Gráfica 62 °C\nBomba 4054 RPM", TrayText.Build(true, WatchStatus.From(Snapshot, Fans)));
    }

    [Fact]
    public void El_icono_se_adapta_a_lo_que_haya()
    {
        Assert.Equal("Aethervents\nEl servicio no responde", TrayText.Build(false, null));
        Assert.Equal("Aethervents", TrayText.Build(true, WatchStatus.From(null, FanStatus.Unavailable("x"))));
        Assert.Equal("Aethervents\nGráfica 62 °C", TrayText.Build(true, new WatchStatus(null, 62, [])));
    }

    /// <summary>Windows corta (o rechaza) los textos de más de 127 caracteres.</summary>
    [Fact]
    public void El_texto_del_icono_siempre_cabe()
    {
        var many = Enumerable.Range(0, 30).Select(i => new WatchFan("c" + i, null, "Bomba", 4000 + i, 50, true, IsPump: true)).ToArray();
        Assert.InRange(TrayText.Build(true, new WatchStatus(100, 100, many)).Length, 1, TrayText.MaxLength);
    }
}
