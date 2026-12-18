using System.Text.Json;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.Core.Tests;

/// <summary>I5: luces por zona. Qué color va a cada LED y cómo se guardan las zonas.</summary>
public sealed class LightingZonesTests
{
    private static readonly RgbColor Red = new(255, 0, 0);
    private static readonly RgbColor Blue = new(0, 0, 255);

    private static OpenRgbZone Zone(string name, uint leds) => new(name, 1, leds);

    [Fact]
    public void Cada_LED_lleva_el_color_de_su_zona()
    {
        var colors = LightingZones.Compose([Zone("A", 2), Zone("B", 3)], 5, Red, new Dictionary<string, RgbColor> { ["B"] = Blue });
        Assert.Equal([Red, Red, Blue, Blue, Blue], colors);
    }

    [Fact]
    public void Si_las_zonas_no_cubren_todos_los_LED_el_resto_va_con_el_dispositivo()
    {
        var colors = LightingZones.Compose([Zone("A", 2)], 4, Red, new Dictionary<string, RgbColor> { ["A"] = Blue });
        Assert.Equal([Blue, Blue, Red, Red], colors);
    }

    [Fact]
    public void Nunca_manda_mas_LED_de_los_que_tiene_el_dispositivo()
    {
        var colors = LightingZones.Compose([Zone("A", 3), Zone("B", 3)], 4, Red, new Dictionary<string, RgbColor> { ["B"] = Blue });
        Assert.Equal([Red, Red, Red, Blue], colors);
    }

    [Fact]
    public void Una_zona_sin_LED_no_cuenta()
    {
        var colors = LightingZones.Compose([Zone("Tira", 0), Zone("B", 2)], 2, Red, new Dictionary<string, RgbColor> { ["Tira"] = Blue });
        Assert.Equal([Red, Red], colors);
    }

    [Theory]
    [InlineData(LightingMode.Static, true)]
    [InlineData(LightingMode.Temperature, true)]
    [InlineData(LightingMode.Off, true)]
    [InlineData(LightingMode.Breathing, true)]
    [InlineData(LightingMode.Rainbow, false)]
    [InlineData(LightingMode.Hardware, false)]
    public void Arcoiris_y_los_efectos_del_dispositivo_van_siempre_por_todo(LightingMode mode, bool applies)
    {
        var effect = new LightingEffect { Mode = mode, Zones = new() { ["A"] = new LightingEffect { Mode = LightingMode.Static } } };
        Assert.Equal(applies, LightingZones.Applies(effect));
        Assert.Equal(applies, LightingZones.DeviceAllowsZones(mode));
    }

    [Fact]
    public void Sin_zonas_es_como_ahora()
    {
        Assert.False(LightingZones.Applies(new LightingEffect { Mode = LightingMode.Static }));
        Assert.False(LightingZones.Applies(new LightingEffect { Mode = LightingMode.Static, Zones = new() }));
    }

    [Fact]
    public void Una_zona_nueva_empieza_como_el_dispositivo_pero_con_un_modo_de_zona()
    {
        var device = new LightingEffect { Mode = LightingMode.Rainbow, Color = "#112233", HardwareMode = "Wave",
            Zones = new() { ["A"] = new LightingEffect() } };
        var zone = LightingZones.StartFrom(device);
        Assert.Equal(LightingMode.Static, zone.Mode);
        Assert.Equal("#112233", zone.Color);
        Assert.Null(zone.Zones);
        Assert.Null(zone.HardwareMode);

        var temp = LightingZones.StartFrom(new LightingEffect { Mode = LightingMode.Temperature });
        Assert.Equal(LightingMode.Temperature, temp.Mode);
    }

    [Fact]
    public void Al_corregir_una_zona_no_puede_llevar_arcoiris_ni_zonas_dentro()
    {
        var effect = new LightingEffect
        {
            Mode = LightingMode.Static,
            Zones = new()
            {
                ["A"] = new LightingEffect { Mode = LightingMode.Rainbow, Zones = new() { ["x"] = new LightingEffect() } },
                [" "] = new LightingEffect(),
            },
        };
        effect.Normalize();
        Assert.Equal(["A"], effect.Zones!.Keys);
        Assert.Equal(LightingMode.Static, effect.Zones["A"].Mode);
        Assert.Null(effect.Zones["A"].Zones);
    }

    [Fact]
    public void Sin_ninguna_zona_propia_queda_en_nada()
    {
        var effect = new LightingEffect { Zones = new() };
        effect.Normalize();
        Assert.Null(effect.Zones);
    }

    [Fact]
    public void La_copia_no_comparte_las_zonas()
    {
        var effect = new LightingEffect { Zones = new() { ["A"] = new LightingEffect { Color = "#FF0000" } } };
        var copy = effect.Clone();
        copy.Zones!["A"].Color = "#0000FF";
        Assert.Equal("#FF0000", effect.Zones["A"].Color);
    }

    [Fact]
    public void Aplicar_a_todos_no_copia_las_zonas()
    {
        var s = new LightingSettings();
        var effect = new LightingEffect { Mode = LightingMode.Static, Zones = new() { ["A"] = new LightingEffect() } };
        s.ApplyToAll(effect, ["d1", "d2"]);
        Assert.Null(s.Custom["d1"].Zones);
        Assert.Null(s.Custom["d2"].Zones);
    }

    [Fact]
    public void Las_zonas_se_guardan_y_se_leen()
    {
        var s = new LightingSettings();
        s.Custom["placa"] = new LightingEffect
        {
            Mode = LightingMode.Static,
            Zones = new() { ["Aura Addressable 1"] = new LightingEffect { Mode = LightingMode.Off } },
        };
        string json = JsonSerializer.Serialize(s, SettingsJson.Default.LightingSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.LightingSettings)!;
        back.Normalize();
        Assert.Equal(LightingMode.Off, back.Custom["placa"].Zones!["Aura Addressable 1"].Mode);
    }

    [Fact]
    public void Las_zonas_viajan_por_IPC()
    {
        var status = new LightingStatus(true, null,
            [new LightingDeviceInfo("k", "Placa", "Placa base", 2, 5, true, true,
                ZoneList: [new LightingZoneInfo("A", 2, "#FF0000", Own: true), new LightingZoneInfo("B", 3)])],
            new LightingSettings());
        string json = JsonSerializer.Serialize(status, AetherventsJson.Default.LightingStatus);
        var back = JsonSerializer.Deserialize(json, AetherventsJson.Default.LightingStatus)!;
        Assert.Equal(2, back.Devices[0].ZoneList!.Length);
        Assert.True(back.Devices[0].ZoneList![0].Own);
    }
}

/// <summary>I5: si el dispositivo no tiene dos zonas con LED, se explica en vez de esconder el apartado.</summary>
public sealed class LightingZonesExplainTests
{
    private static LightingZoneInfo Z(string name, int leds) => new(name, leds);

    [Fact]
    public void Con_dos_zonas_con_LED_se_pueden_repartir()
    {
        Assert.True(LightingZones.CanSplit([Z("A", 1), Z("B", 3)]));
        Assert.Equal("", LightingZones.Explain([Z("A", 1), Z("B", 3)]));
    }

    [Fact]
    public void Con_una_sola_zona_con_LED_no_se_puede_y_se_dice_cual_y_cuales_estan_vacias()
    {
        var zones = new[] { Z("Aura Mainboard", 4), Z("Addressable 1", 0), Z("Addressable 2", 0), Z("Addressable 3", 0) };
        Assert.False(LightingZones.CanSplit(zones));
        string text = LightingZones.Explain(zones);
        Assert.Contains("4 zonas", text);
        Assert.Contains("Aura Mainboard", text);
        Assert.Contains("Addressable 1", text);
        Assert.Contains("OpenRGB", text);
    }

    [Fact]
    public void Con_ninguna_zona_con_LED_tambien_se_explica()
    {
        string text = LightingZones.Explain([Z("A", 0), Z("B", 0)]);
        Assert.Contains("ninguna", text);
    }

    [Fact]
    public void Con_menos_de_dos_zonas_no_hay_nada_que_decir()
    {
        Assert.Equal("", LightingZones.Explain([Z("A", 4)]));
        Assert.Equal("", LightingZones.Explain([]));
        Assert.False(LightingZones.CanSplit([Z("A", 4)]));
    }
}
