using System.Text.Json;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.Core.Tests;

/// <summary>I6: el modo «Por LED». Cada LED lleva el color que se le pinta; los que no, apagados.</summary>
public sealed class LightingLedsTests
{
    private static readonly RgbColor Red = new(255, 0, 0);
    private static readonly RgbColor Blue = new(0, 0, 255);

    [Fact]
    public void Cada_LED_lleva_su_color_y_los_no_pintados_van_apagados()
    {
        var colors = LightingLeds.Compose(4, new Dictionary<int, string> { [1] = "#FF0000", [3] = "#0000FF" }, 100);
        Assert.Equal([RgbColor.Black, Red, RgbColor.Black, Blue], colors);
    }

    [Fact]
    public void Se_aplica_el_brillo_del_dispositivo()
    {
        var colors = LightingLeds.Compose(1, new Dictionary<int, string> { [0] = "#FF0000" }, 50);
        Assert.Equal(Red.Scale(0.5), colors[0]);
    }

    [Fact]
    public void Un_LED_fuera_del_dispositivo_o_un_color_malo_no_hace_nada()
    {
        var colors = LightingLeds.Compose(2, new Dictionary<int, string> { [5] = "#FF0000", [-1] = "#FF0000", [0] = "rojo" }, 100);
        Assert.Equal([RgbColor.Black, RgbColor.Black], colors);
        Assert.Empty(LightingLeds.Compose(0, null, 100));
    }

    [Theory]
    [InlineData(LightingMode.PerLed, true)]
    [InlineData(LightingMode.Static, false)]
    [InlineData(LightingMode.Temperature, false)]
    [InlineData(LightingMode.Off, false)]
    public void Los_colores_por_LED_solo_se_usan_en_el_modo_Por_LED(LightingMode mode, bool applies)
    {
        var effect = new LightingEffect { Mode = mode, Leds = new() { [0] = "#FF0000" } };
        Assert.Equal(applies, LightingLeds.Applies(effect));
    }

    [Fact]
    public void Por_LED_no_reparte_por_zonas_ni_vale_para_una_zona()
    {
        Assert.False(LightingZones.DeviceAllowsZones(LightingMode.PerLed));
        Assert.False(LightingZones.IsZoneMode(LightingMode.PerLed));
    }

    [Fact]
    public void Por_LED_se_llama_asi()
    {
        Assert.Equal("Por LED", LightingEffects.ModeName(LightingMode.PerLed));
        Assert.DoesNotContain(LightingMode.PerLed, LightingEffects.GeneralModes);
    }

    [Fact]
    public void El_color_que_se_ve_en_la_lista_es_el_del_primer_LED_pintado()
    {
        var effect = new LightingEffect { Mode = LightingMode.PerLed, Leds = new() { [2] = "#0000FF", [1] = "#FF0000" } };
        Assert.Equal(Red, LightingEffects.ColorAt(effect, 0, null));
        Assert.Equal(RgbColor.Black, LightingEffects.ColorAt(new LightingEffect { Mode = LightingMode.PerLed }, 0, null));
    }

    [Fact]
    public void Todos_a_la_vez_no_pone_Por_LED()
    {
        var s = new LightingSettings();
        s.Custom["d"] = new LightingEffect { Mode = LightingMode.Static };
        s.SetAllMode(LightingMode.PerLed);
        Assert.Equal(LightingMode.Static, s.Custom["d"].Mode);
        Assert.NotEqual(LightingMode.PerLed, s.Mode);
    }

    [Fact]
    public void Aplicar_a_todos_desde_Por_LED_deja_color_fijo_sin_copiar_los_LED()
    {
        var s = new LightingSettings();
        var effect = new LightingEffect { Mode = LightingMode.PerLed, Color = "#112233", Leds = new() { [0] = "#FF0000" } };
        s.ApplyToAll(effect, ["d1"]);
        Assert.Equal(LightingMode.Static, s.Custom["d1"].Mode);
        Assert.Equal("#112233", s.Custom["d1"].Color);
        Assert.Null(s.Custom["d1"].Leds);
        Assert.Equal(LightingMode.Static, s.Mode);
    }

    [Fact]
    public void Al_corregir_se_quitan_los_malos_y_los_colores_quedan_en_mayusculas()
    {
        var effect = new LightingEffect { Leds = new() { [0] = "#ff0000", [-2] = "#00FF00", [1] = "nada" } };
        effect.Normalize();
        Assert.Equal([0], effect.Leds!.Keys);
        Assert.Equal("#FF0000", effect.Leds[0]);
    }

    [Fact]
    public void Una_zona_no_puede_ir_Por_LED_ni_llevar_LED()
    {
        var effect = new LightingEffect
        {
            Mode = LightingMode.Static,
            Zones = new() { ["A"] = new LightingEffect { Mode = LightingMode.PerLed, Leds = new() { [0] = "#FF0000" } } },
        };
        effect.Normalize();
        Assert.Equal(LightingMode.Static, effect.Zones!["A"].Mode);
        Assert.Null(effect.Zones["A"].Leds);
    }

    [Fact]
    public void La_copia_no_comparte_los_LED()
    {
        var effect = new LightingEffect { Leds = new() { [0] = "#FF0000" } };
        var copy = effect.Clone();
        copy.Leds![0] = "#0000FF";
        Assert.Equal("#FF0000", effect.Leds[0]);
    }

    [Fact]
    public void Por_LED_y_sus_colores_se_guardan_y_se_leen()
    {
        var s = new LightingSettings();
        s.Custom["placa"] = new LightingEffect { Mode = LightingMode.PerLed, Leds = new() { [2] = "#FF0000" } };
        string json = JsonSerializer.Serialize(s, SettingsJson.Default.LightingSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.LightingSettings)!;
        back.Normalize();
        Assert.Equal(LightingMode.PerLed, back.Custom["placa"].Mode);
        Assert.Equal("#FF0000", back.Custom["placa"].Leds![2]);
    }

    [Fact]
    public void Los_nombres_de_los_LED_viajan_por_IPC()
    {
        var status = new LightingStatus(true, null,
            [new LightingDeviceInfo("k", "Placa", "Placa base", 1, 2, true, true, LedNames: ["Logo", "Chipset"])],
            new LightingSettings());
        string json = JsonSerializer.Serialize(status, AetherventsJson.Default.LightingStatus);
        var back = JsonSerializer.Deserialize(json, AetherventsJson.Default.LightingStatus)!;
        Assert.Equal(["Logo", "Chipset"], back.Devices[0].LedNames!);
    }

    [Theory]
    [InlineData(null, 0, "LED 1")]
    [InlineData("", 2, "LED 3")]
    [InlineData("Logo", 0, "Logo")]
    public void Cada_LED_tiene_nombre(string? name, int index, string expected)
    {
        Assert.Equal(expected, LightingLeds.Name(name is null ? null : [name, name, name], index));
    }
}
