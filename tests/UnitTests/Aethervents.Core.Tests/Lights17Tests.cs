using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.Core.Tests;

/// <summary>H2: las luces avisan en rojo cuando pasa algo grave.</summary>
public class LightingAlertTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    private static FanStatus Fans(bool hot = false, float pumpRpm = 3500, bool everSpun = true) => new(true, null, hot, false,
        [new FanChannelInfo("p", "f", "Bomba", FanMode.Bios, 60, 100, pumpRpm, LockReason: "Bomba", EverSpun: everSpun),
         new FanChannelInfo("c", "g", "Caja", FanMode.Auto, 60, 30, 0, EverSpun: true)]);

    [Fact]
    public void Con_todo_bien_no_avisa() => Assert.False(new LightingAlert().Update(T0, Fans()));

    [Fact]
    public void Con_mucho_calor_avisa_al_momento_y_para_al_enfriarse()
    {
        var alert = new LightingAlert();
        Assert.True(alert.Update(T0, Fans(hot: true)));
        Assert.False(alert.Update(T0.AddSeconds(2), Fans()));
    }

    [Fact]
    public void Una_bomba_lenta_avisa_solo_si_dura()
    {
        var alert = new LightingAlert();
        Assert.False(alert.Update(T0, Fans(pumpRpm: 0)));
        Assert.False(alert.Update(T0.AddSeconds(4), Fans(pumpRpm: 0)));
        Assert.True(alert.Update(T0.AddSeconds(8), Fans(pumpRpm: 0)));
        Assert.False(alert.Update(T0.AddSeconds(10), Fans()));
    }

    [Fact]
    public void Un_conector_vacio_no_es_una_bomba_parada()
    {
        var alert = new LightingAlert();
        alert.Update(T0, Fans(pumpRpm: 0, everSpun: false));
        Assert.False(alert.Update(T0.AddSeconds(30), Fans(pumpRpm: 0, everSpun: false)));
    }

    [Fact]
    public void El_aviso_pone_todo_en_rojo_sin_tocar_los_ajustes()
    {
        var settings = new LightingSettings { Enabled = true, DisabledDevices = ["raton"] };
        settings.Custom["placa"] = new LightingEffect { Mode = LightingMode.Rainbow };

        var red = LightingAlert.Override(settings);

        Assert.Equal((LightingMode.Breathing, "#FF0000"), (red.EffectFor("placa").Mode, red.EffectFor("placa").Color));
        Assert.Equal(["raton"], red.DisabledDevices);
        Assert.Equal(LightingMode.Rainbow, settings.EffectFor("placa").Mode);
    }
}

/// <summary>H3: volver a abrir OpenRGB si se cierra, sin insistir para siempre.</summary>
public class OpenRgbKeeperTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Se_vuelve_a_abrir_como_mucho_tres_veces_hasta_que_conecte()
    {
        var keeper = new OpenRgbKeeper();
        Assert.True(keeper.ShouldOpen(false, T0));
        Assert.False(keeper.ShouldOpen(false, T0.AddSeconds(30)));
        Assert.True(keeper.ShouldOpen(false, T0.AddMinutes(1)));
        Assert.True(keeper.ShouldOpen(false, T0.AddMinutes(2)));
        Assert.False(keeper.ShouldOpen(false, T0.AddMinutes(30)));

        Assert.False(keeper.ShouldOpen(true, T0.AddMinutes(31)));
        Assert.True(keeper.ShouldOpen(false, T0.AddMinutes(32)));
    }
}

/// <summary>I6: combinaciones de colores por LED guardadas con nombre.</summary>
public class LedProfileTests
{
    private static readonly Dictionary<int, string> Colors = new() { [0] = "#FF0000", [2] = "#00FF00" };

    [Fact]
    public void Se_guarda_y_se_carga_en_su_dispositivo()
    {
        var settings = new LightingSettings();
        Assert.Null(settings.SaveLedProfile("placa", " Navidad ", Colors));
        var profile = Assert.Single(settings.LedProfilesFor("placa"));
        Assert.Equal("Navidad", profile.Name);
        Assert.Empty(settings.LedProfilesFor("raton"));

        settings.LoadLedProfile("placa", "Navidad");
        var effect = settings.EffectFor("placa");
        Assert.Equal(LightingMode.PerLed, effect.Mode);
        Assert.Equal(Colors, effect.Leds);

        // Cambiar los LED después no cambia lo guardado.
        effect.Leds![0] = "#0000FF";
        Assert.Equal("#FF0000", settings.LedProfilesFor("placa").Single().Leds[0]);
    }

    [Fact]
    public void Con_el_mismo_nombre_se_reemplaza_y_se_puede_borrar()
    {
        var settings = new LightingSettings();
        settings.SaveLedProfile("placa", "Uno", Colors);
        settings.SaveLedProfile("placa", "uno", new() { [1] = "#FFFFFF" });
        Assert.Equal([1], Assert.Single(settings.LedProfilesFor("placa")).Leds.Keys);
        settings.DeleteLedProfile("placa", "Uno");
        Assert.Empty(settings.LedProfilesFor("placa"));
    }

    [Fact]
    public void Sin_nombre_o_con_demasiados_no_se_guarda()
    {
        var settings = new LightingSettings();
        Assert.NotNull(settings.SaveLedProfile("placa", "  ", Colors));
        for (int i = 0; i < LightingSettings.MaxLedProfiles; i++)
            Assert.Null(settings.SaveLedProfile("placa", $"P{i}", Colors));
        Assert.NotNull(settings.SaveLedProfile("placa", "Otro", Colors));
    }

    [Fact]
    public void Sobreviven_al_archivo_y_a_la_copia()
    {
        var settings = new LightingSettings();
        settings.SaveLedProfile("placa", "Uno", Colors);
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(settings, SettingsJson.Default.LightingSettings), SettingsJson.Default.LightingSettings)!;
        back.LedProfiles.Add(new LedProfile("", "placa", new() { [0] = "#FFFFFF" }));
        back.Normalize();
        Assert.Equal(Colors, Assert.Single(back.Clone().LedProfilesFor("placa")).Leds);
    }
}
