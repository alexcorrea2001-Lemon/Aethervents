using System.Text.Json;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.Core.Tests;

/// <summary>I6: color propio por LED.</summary>
public sealed class LightingLedsTests
{
    private static readonly RgbColor Red = new(255, 0, 0);
    private static readonly RgbColor Green = new(0, 255, 0);

    [Fact]
    public void Los_LED_con_color_propio_lo_llevan_y_los_demas_no_cambian()
    {
        var colors = new[] { Green, Green, Green, Green };
        LightingLeds.Apply(colors, new Dictionary<int, string> { [1] = "#FF0000", [3] = "#FF0000" }, 100);
        Assert.Equal([Green, Red, Green, Red], colors);
    }

    [Fact]
    public void Se_aplica_el_brillo_del_dispositivo()
    {
        var colors = new[] { Green };
        LightingLeds.Apply(colors, new Dictionary<int, string> { [0] = "#FF0000" }, 50);
        Assert.Equal(Red.Scale(0.5), colors[0]);
    }

    [Fact]
    public void Un_LED_fuera_del_dispositivo_o_un_color_malo_no_hace_nada()
    {
        var colors = new[] { Green, Green };
        LightingLeds.Apply(colors, new Dictionary<int, string> { [5] = "#FF0000", [-1] = "#FF0000", [0] = "rojo" }, 100);
        Assert.Equal([Green, Green], colors);
    }

    [Theory]
    [InlineData(LightingMode.Static, true)]
    [InlineData(LightingMode.Temperature, true)]
    [InlineData(LightingMode.Breathing, true)]
    [InlineData(LightingMode.Off, false)]
    [InlineData(LightingMode.Rainbow, false)]
    [InlineData(LightingMode.Hardware, false)]
    public void Solo_se_usan_si_el_modo_lo_permite(LightingMode mode, bool applies)
    {
        var effect = new LightingEffect { Mode = mode, Leds = new() { [0] = "#FF0000" } };
        Assert.Equal(applies, LightingLeds.Applies(effect));
        Assert.Equal(applies, LightingLeds.DeviceAllows(mode));
    }

    [Fact]
    public void Sin_LED_propios_es_como_ahora()
    {
        Assert.False(LightingLeds.Applies(new LightingEffect { Mode = LightingMode.Static }));
        Assert.False(LightingLeds.Applies(new LightingEffect { Mode = LightingMode.Static, Leds = new() }));
    }

    [Fact]
    public void Al_corregir_se_quitan_los_malos_y_los_colores_quedan_en_mayusculas()
    {
        var effect = new LightingEffect { Leds = new() { [0] = "#ff0000", [-2] = "#00FF00", [1] = "nada" } };
        effect.Normalize();
        Assert.Equal([0], effect.Leds!.Keys);
        Assert.Equal("#FF0000", effect.Leds[0]);

        var empty = new LightingEffect { Leds = new() { [1] = "x" } };
        empty.Normalize();
        Assert.Null(empty.Leds);
    }

    [Fact]
    public void La_copia_no_comparte_los_LED_y_aplicar_a_todos_no_los_copia()
    {
        var effect = new LightingEffect { Mode = LightingMode.Static, Leds = new() { [0] = "#FF0000" } };
        var copy = effect.Clone();
        copy.Leds![0] = "#0000FF";
        Assert.Equal("#FF0000", effect.Leds[0]);

        var s = new LightingSettings();
        s.ApplyToAll(effect, ["d1"]);
        Assert.Null(s.Custom["d1"].Leds);
    }

    [Fact]
    public void Una_zona_no_puede_llevar_LED_propios()
    {
        var effect = new LightingEffect
        {
            Mode = LightingMode.Static,
            Zones = new() { ["A"] = new LightingEffect { Leds = new() { [0] = "#FF0000" } } },
        };
        effect.Normalize();
        Assert.Null(effect.Zones!["A"].Leds);
    }

    [Fact]
    public void Los_LED_se_guardan_y_se_leen()
    {
        var s = new LightingSettings();
        s.Custom["placa"] = new LightingEffect { Mode = LightingMode.Static, Leds = new() { [2] = "#FF0000" } };
        string json = JsonSerializer.Serialize(s, SettingsJson.Default.LightingSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.LightingSettings)!;
        back.Normalize();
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
