using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;

namespace Aethervents.Core.Tests;

public sealed class RgbColorTests
{
    [Theory]
    [InlineData("#FF8000", 255, 128, 0)]
    [InlineData("ff8000", 255, 128, 0)]
    [InlineData("#F80", 255, 136, 0)]
    public void Lee_colores_hex(string hex, int r, int g, int b) =>
        Assert.Equal(new RgbColor((byte)r, (byte)g, (byte)b), RgbColor.TryParse(hex));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public void Rechaza_colores_mal_escritos(string? hex) => Assert.Null(RgbColor.TryParse(hex));

    [Fact]
    public void Escribe_hex_en_mayusculas() => Assert.Equal("#0A0BFF", new RgbColor(10, 11, 255).ToHex());

    [Fact]
    public void Escala_y_mezcla()
    {
        Assert.Equal(new RgbColor(100, 50, 0), new RgbColor(200, 100, 0).Scale(0.5));
        Assert.Equal(new RgbColor(128, 128, 128), RgbColor.Black.Lerp(new RgbColor(255, 255, 255), 0.5));
    }

    [Theory]
    [InlineData(0, 255, 0, 0)]
    [InlineData(120, 0, 255, 0)]
    [InlineData(240, 0, 0, 255)]
    [InlineData(360, 255, 0, 0)]
    public void Convierte_desde_tono(double hue, int r, int g, int b) =>
        Assert.Equal(new RgbColor((byte)r, (byte)g, (byte)b), RgbColor.FromHsv(hue, 1, 1));

    [Fact]
    public void Ida_y_vuelta_por_hsv()
    {
        var color = new RgbColor(0x8B, 0x5C, 0xF6);
        var (h, s, v) = color.ToHsv();
        var back = RgbColor.FromHsv(h, s, v);
        Assert.InRange(Math.Abs(back.R - color.R) + Math.Abs(back.G - color.G) + Math.Abs(back.B - color.B), 0, 3);
    }
}

public sealed class LightingSettingsTests
{
    [Fact]
    public void Por_defecto_no_toca_nada_y_trae_tres_tramos()
    {
        var s = new LightingSettings();
        s.Normalize();

        Assert.False(s.Enabled);
        Assert.Equal(LightingMode.Temperature, s.Mode);
        Assert.Equal([60f, 80f, null], s.Bands.Select(b => b.UpTo));
    }

    [Fact]
    public void Normalize_corrige_valores_fuera_de_rango()
    {
        var s = new LightingSettings { Brightness = 150, Speed = 0, Color = "rojo", Port = 0, Mode = (LightingMode)99 };
        s.Normalize();

        Assert.Equal(100, s.Brightness);
        Assert.Equal(1, s.Speed);
        Assert.Equal("#8B5CF6", s.Color);
        Assert.Equal(6742, s.Port);
        Assert.Equal(LightingMode.Temperature, s.Mode);
    }

    [Fact]
    public void Los_tramos_se_ordenan_y_el_ultimo_queda_sin_limite()
    {
        var bands = LightingSettings.NormalizeBands(
        [
            new() { UpTo = 80, Color = "#FFFF00" },
            new() { UpTo = 50, Color = "#00FF00" },
            new() { UpTo = 95, Color = "#FF0000" },
        ]);

        Assert.Equal([50f, 80f, null], bands.Select(b => b.UpTo));
        Assert.Equal("#FF0000", bands[^1].Color);
    }

    [Fact]
    public void Tramos_con_el_mismo_limite_se_quedan_en_uno()
    {
        var bands = LightingSettings.NormalizeBands(
        [
            new() { UpTo = 60, Color = "#00FF00" },
            new() { UpTo = 60, Color = "#0000FF" },
            new() { UpTo = null, Color = "#FF0000" },
        ]);

        Assert.Equal(2, bands.Count);
        Assert.Equal("#00FF00", bands[0].Color);
    }

    [Fact]
    public void Limites_fuera_de_rango_se_ajustan()
    {
        var bands = LightingSettings.NormalizeBands([new() { UpTo = 5 }, new() { UpTo = null }]);
        Assert.Equal(LightingSettings.MinBandTemp, bands[0].UpTo);
    }

    [Fact]
    public void Sin_tramos_vuelven_los_de_fabrica() =>
        Assert.Equal(3, LightingSettings.NormalizeBands([]).Count);

    [Fact]
    public void Se_guarda_en_json_y_se_lee_igual()
    {
        var s = new LightingSettings { Enabled = true, Mode = LightingMode.Rainbow, DisabledDevices = ["a|b"] };
        s.Normalize();

        string json = JsonSerializer.Serialize(s, SettingsJson.Default.LightingSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.LightingSettings)!;
        back.Normalize();

        Assert.True(back.Enabled);
        Assert.Equal(LightingMode.Rainbow, back.Mode);
        Assert.Equal(["a|b"], back.DisabledDevices);
        Assert.Contains("\"Rainbow\"", json);
    }

    [Fact]
    public void El_estado_viaja_por_IPC()
    {
        var status = new LightingStatus(true, null,
            [new LightingDeviceInfo("k", "ASUS TUF", "Placa base", 3, 30, true, true)], new LightingSettings(), "#FF0000", 45f);

        string json = JsonSerializer.Serialize(status, AetherventsJson.Default.LightingStatus);
        var back = JsonSerializer.Deserialize(json, AetherventsJson.Default.LightingStatus)!;

        Assert.Single(back.Devices);
        Assert.Equal("#FF0000", back.CurrentColor);
    }
}

public sealed class LightingEffectsTests
{
    private static readonly List<TemperatureBand> Bands = LightingSettings.DefaultBands();
    private static readonly RgbColor Green = new(0x22, 0xC5, 0x5E);
    private static readonly RgbColor Yellow = new(0xFA, 0xCC, 0x15);
    private static readonly RgbColor Red = new(0xEF, 0x44, 0x44);

    [Theory]
    [InlineData(30f, 0)]
    [InlineData(59.9f, 0)]
    [InlineData(60f, 1)]
    [InlineData(79f, 1)]
    [InlineData(80f, 2)]
    [InlineData(120f, 2)]
    public void Cada_temperatura_cae_en_su_tramo(float t, int expected) =>
        Assert.Equal(expected, LightingEffects.BandIndex(Bands, t));

    [Fact]
    public void Sin_paso_suave_el_color_salta_en_el_limite()
    {
        Assert.Equal(Green, LightingEffects.ForTemperature(Bands, 59.9f, smooth: false));
        Assert.Equal(Yellow, LightingEffects.ForTemperature(Bands, 60f, smooth: false));
        Assert.Equal(Red, LightingEffects.ForTemperature(Bands, 85f, smooth: false));
    }

    [Fact]
    public void Con_paso_suave_el_limite_es_la_mezcla_mitad_y_mitad()
    {
        Assert.Equal(Green.Lerp(Yellow, 0.5), LightingEffects.ForTemperature(Bands, 60f, smooth: true));
        Assert.Equal(Green, LightingEffects.ForTemperature(Bands, 50f, smooth: true));
        Assert.Equal(Yellow, LightingEffects.ForTemperature(Bands, 70f, smooth: true));
    }

    [Fact]
    public void Con_paso_suave_el_color_no_da_saltos()
    {
        // Entre 40 y 100 °C, de décima en décima, ningún canal cambia más de unas pocas unidades de golpe.
        var previous = LightingEffects.ForTemperature(Bands, 40f, true);
        for (float t = 40.1f; t < 100; t += 0.1f)
        {
            var current = LightingEffects.ForTemperature(Bands, t, true);
            Assert.InRange(Math.Abs(current.R - previous.R) + Math.Abs(current.G - previous.G) + Math.Abs(current.B - previous.B), 0, 12);
            previous = current;
        }
    }

    [Fact]
    public void Sin_lectura_usa_el_primer_tramo() =>
        Assert.Equal(Green, LightingEffects.ForTemperature(Bands, null, true));

    [Fact]
    public void El_brillo_escala_el_color()
    {
        var s = new LightingSettings { Mode = LightingMode.Static, Color = "#C86400", Brightness = 50 };
        Assert.Equal(new RgbColor(100, 50, 0), LightingEffects.ColorAt(s, 0, null));
    }

    [Fact]
    public void Apagada_es_negro() =>
        Assert.Equal(RgbColor.Black, LightingEffects.ColorAt(new LightingSettings { Mode = LightingMode.Off }, 3, 50));

    [Fact]
    public void La_respiracion_nunca_apaga_del_todo_y_llega_al_maximo()
    {
        var s = new LightingSettings { Mode = LightingMode.Breathing, Color = "#FFFFFF", Speed = 5 };
        double period = LightingEffects.PeriodSeconds(LightingMode.Breathing, 5);

        var dark = LightingEffects.ColorAt(s, 0, null);
        var bright = LightingEffects.ColorAt(s, period / 2, null);

        Assert.InRange((int)dark.R, 10, 15);
        Assert.Equal(255, bright.R);
    }

    [Fact]
    public void El_arcoiris_da_la_vuelta_en_un_periodo()
    {
        var s = new LightingSettings { Mode = LightingMode.Rainbow, Speed = 10 };
        double period = LightingEffects.PeriodSeconds(LightingMode.Rainbow, 10);

        Assert.Equal(LightingEffects.ColorAt(s, 0, null), LightingEffects.ColorAt(s, period, null));
        Assert.NotEqual(LightingEffects.ColorAt(s, 0, null), LightingEffects.ColorAt(s, period / 3, null));
    }

    [Fact]
    public void Mas_velocidad_es_un_periodo_mas_corto()
    {
        Assert.True(LightingEffects.PeriodSeconds(LightingMode.Breathing, 10) < LightingEffects.PeriodSeconds(LightingMode.Breathing, 1));
        Assert.True(LightingEffects.PeriodSeconds(LightingMode.Rainbow, 10) < LightingEffects.PeriodSeconds(LightingMode.Rainbow, 1));
    }

    [Theory]
    [InlineData(LightingSource.Cpu, 50f)]
    [InlineData(LightingSource.Gpu, 70f)]
    [InlineData(LightingSource.Max, 70f)]
    public void Elige_la_temperatura(LightingSource source, float expected) =>
        Assert.Equal(expected, LightingEffects.Temperature(source, 50f, 70f));

    [Fact]
    public void La_mas_alta_sin_gpu_usa_la_cpu() =>
        Assert.Equal(50f, LightingEffects.Temperature(LightingSource.Max, 50f, null));
}

public sealed class OpenRgbProtocolTests
{
    [Fact]
    public void La_cabecera_lleva_ORGB_y_los_tres_numeros()
    {
        var packet = OpenRgbProtocol.Packet(3, OpenRgbProtocol.UpdateLeds, new byte[] { 1, 2 });

        Assert.Equal("ORGB"u8.ToArray(), packet[..4]);
        var (dev, id, size) = OpenRgbProtocol.ReadHeader(packet);
        Assert.Equal(3u, dev);
        Assert.Equal(OpenRgbProtocol.UpdateLeds, id);
        Assert.Equal(2, size);
        Assert.Equal(18, packet.Length);
    }

    [Fact]
    public void Rechaza_cabeceras_ajenas()
    {
        Assert.Throws<FormatException>(() => OpenRgbProtocol.ReadHeader(new byte[16]));
        var huge = OpenRgbProtocol.Packet(0, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(huge.AsSpan(12), uint.MaxValue);
        Assert.Throws<FormatException>(() => OpenRgbProtocol.ReadHeader(huge));
    }

    [Fact]
    public void El_nombre_del_cliente_termina_en_nulo()
    {
        var packet = OpenRgbProtocol.ClientNameRequest("Aethervents");
        Assert.Equal(12, OpenRgbProtocol.ReadHeader(packet).Size);
        Assert.Equal(0, packet[^1]);
    }

    [Fact]
    public void La_peticion_de_datos_lleva_la_version_salvo_en_la_0()
    {
        Assert.Equal(0, OpenRgbProtocol.ReadHeader(OpenRgbProtocol.ControllerDataRequest(2, 0)).Size);
        var v4 = OpenRgbProtocol.ControllerDataRequest(2, 4);
        Assert.Equal(4u, OpenRgbProtocol.ReadUInt32(v4.AsSpan(16)));
        Assert.Equal(2u, OpenRgbProtocol.ReadHeader(v4).DeviceIndex);
    }

    [Fact]
    public void Los_colores_van_en_RGB_con_un_byte_de_relleno_y_el_tamano_se_cuenta_a_si_mismo()
    {
        var packet = OpenRgbProtocol.UpdateLedsRequest(1, [new RgbColor(10, 20, 30), new RgbColor(40, 50, 60)]);
        var payload = packet.AsSpan(16);

        Assert.Equal(14, OpenRgbProtocol.ReadHeader(packet).Size);
        Assert.Equal(14u, BinaryPrimitives.ReadUInt32LittleEndian(payload));
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(payload[4..]));
        Assert.Equal(new byte[] { 10, 20, 30, 0, 40, 50, 60, 0 }, payload[6..].ToArray());
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(4u)]
    public void Lee_un_controlador_en_cada_version(uint version)
    {
        byte[] data = FakeController(version);

        var device = OpenRgbProtocol.ParseController(0, data, version);

        Assert.Equal(0, device.Type);
        Assert.Equal("ASUS TUF GAMING B660-PLUS WIFI D4", device.Name);
        Assert.Equal(version >= 1 ? "ASUS" : "", device.Vendor);
        Assert.Equal("HID: /dev/hidraw0", device.Location);
        Assert.Equal(["Direct", "Static"], device.Modes.Select(m => m.Name));
        Assert.True(device.HasDirectMode);
        Assert.Equal(2, device.Zones.Length);
        Assert.Equal(8u, device.Zones[1].LedCount);
        Assert.Equal(9, device.LedCount);
        Assert.Equal("ASUS TUF GAMING B660-PLUS WIFI D4|HID: /dev/hidraw0", device.Key);
    }

    [Fact]
    public void Datos_cortados_dan_error_de_formato()
    {
        byte[] data = FakeController(4);
        Assert.Throws<FormatException>(() => OpenRgbProtocol.ParseController(0, data.AsSpan(0, data.Length / 2), 4));
    }

    [Fact]
    public void Nombres_de_tipo_en_español()
    {
        Assert.Equal("Placa base", OpenRgbProtocol.TypeName(0));
        Assert.Equal("Tarjeta gráfica", OpenRgbProtocol.TypeName(2));
        Assert.True(OpenRgbProtocol.IsOffByDefault(1));
        Assert.False(OpenRgbProtocol.IsSupportedType(1));
    }

    /// <summary>Un controlador como lo manda OpenRGB: dos modos, una zona simple y otra con matriz y segmentos.</summary>
    internal static byte[] FakeController(uint version)
    {
        var w = new Writer();
        w.U32(0); // data_size (se rellena al final)
        w.I32(0); // placa base
        w.Str("ASUS TUF GAMING B660-PLUS WIFI D4");
        if (version >= 1)
            w.Str("ASUS");
        w.Str("ASUS Aura USB Device");
        w.Str("1.0");
        w.Str("");
        w.Str("HID: /dev/hidraw0");

        w.U16(2); // modos
        w.I32(0); // activo
        foreach (var name in new[] { "Direct", "Static" })
        {
            w.Str(name);
            w.I32(name == "Direct" ? 0xFFFF : 1);
            w.U32(32); // flags
            w.U32(0); w.U32(0); // speed min/max
            if (version >= 3) { w.U32(0); w.U32(100); }
            w.U32(1); w.U32(1); // colors min/max
            w.U32(0); // speed
            if (version >= 3) w.U32(100);
            w.U32(0); w.U32(1); // direction, color_mode
            w.U16(1); w.Color(255, 0, 0);
        }

        w.U16(2); // zonas
        w.Str("Aura Mainboard"); w.I32(0); w.U32(1); w.U32(1); w.U32(1); w.U16(0);
        if (version >= 4) w.U16(0);
        w.Str("Aura Addressable 1"); w.I32(1); w.U32(0); w.U32(120); w.U32(8);
        w.U16(8 + 2 * 1 * 4); w.U32(1); w.U32(2); w.U32(0); w.U32(1); // matriz 1x2
        if (version >= 4)
        {
            w.U16(1); w.Str("Segmento"); w.I32(1); w.U32(0); w.U32(8);
        }

        w.U16(9); // LED
        for (int i = 0; i < 9; i++) { w.Str($"LED {i}"); w.U32((uint)i); }
        w.U16(9); // colores
        for (int i = 0; i < 9; i++) w.Color(0, 0, 0);

        var bytes = w.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)bytes.Length);
        return bytes;
    }

    private sealed class Writer
    {
        private readonly List<byte> _b = [];
        public void U16(int v) { var t = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(t, (ushort)v); _b.AddRange(t); }
        public void U32(uint v) { var t = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(t, v); _b.AddRange(t); }
        public void I32(int v) { var t = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(t, v); _b.AddRange(t); }
        public void Color(byte r, byte g, byte b) { _b.Add(r); _b.Add(g); _b.Add(b); _b.Add(0); }
        public void Str(string s) { var bytes = Encoding.UTF8.GetBytes(s + "\0"); U16(bytes.Length); _b.AddRange(bytes); }
        public byte[] ToArray() => [.. _b];
    }
}

public sealed class LightingCustomTests
{
    [Fact]
    public void EffectFor_sin_personalizado_devuelve_el_general()
    {
        var s = new LightingSettings { Mode = LightingMode.Static, Color = "#FF0000" };
        Assert.Equal(LightingMode.Static, s.EffectFor("Placa|0").Mode);
        Assert.Equal("#FF0000", s.EffectFor("Placa|0").Color);
        Assert.False(s.IsCustom("Placa|0"));
    }

    [Fact]
    public void Customize_copia_el_general_y_luego_es_independiente()
    {
        var s = new LightingSettings { Mode = LightingMode.Static, Color = "#FF0000" };
        s.Customize("GPU|1");
        Assert.Equal("#FF0000", s.Custom["GPU|1"].Color);
        s.Custom["GPU|1"].Mode = LightingMode.Rainbow;
        Assert.True(s.IsCustom("GPU|1"));
        Assert.Equal(LightingMode.Rainbow, s.EffectFor("GPU|1").Mode);
        Assert.Equal(LightingMode.Static, s.Mode);
    }

    [Fact]
    public void Customize_dos_veces_no_pisa_el_personalizado()
    {
        var s = new LightingSettings();
        s.Customize("GPU|1");
        s.Custom["GPU|1"].Color = "#00FF00";
        s.Customize("GPU|1");
        Assert.Equal("#00FF00", s.Custom["GPU|1"].Color);
    }

    [Fact]
    public void SetGeneral_no_toca_personalizados()
    {
        var s = new LightingSettings();
        s.Customize("GPU|1");
        s.Custom["GPU|1"].Color = "#00FF00";
        s.SetGeneral(new LightingEffect { Mode = LightingMode.Off, Color = "#0000FF" });
        Assert.Equal(LightingMode.Off, s.Mode);
        Assert.Equal("#0000FF", s.Color);
        Assert.Equal("#00FF00", s.EffectFor("GPU|1").Color);
    }

    [Fact]
    public void General_es_una_copia()
    {
        var s = new LightingSettings { Color = "#FF0000" };
        var g = s.General;
        g.Color = "#000000";
        g.Bands[0].Color = "#000000";
        Assert.Equal("#FF0000", s.Color);
        Assert.NotEqual("#000000", s.Bands[0].Color);
    }

    [Fact]
    public void ResetToGeneral_quita_el_personalizado()
    {
        var s = new LightingSettings();
        s.Customize("GPU|1");
        s.ResetToGeneral("GPU|1");
        Assert.False(s.IsCustom("GPU|1"));
    }

    [Fact]
    public void Normalize_quita_claves_vacias_y_efectos_nulos_y_corrige_rangos()
    {
        var s = new LightingSettings
        {
            Custom = new()
            {
                [""] = new LightingEffect(),
                ["A"] = null!,
                ["B"] = new LightingEffect { Brightness = 500, Speed = 0, Color = "nada", Bands = [] },
            },
        };
        s.Normalize();
        Assert.Equal(["B"], s.Custom.Keys.ToArray());
        Assert.Equal(100, s.Custom["B"].Brightness);
        Assert.Equal(1, s.Custom["B"].Speed);
        Assert.Equal("#8B5CF6", s.Custom["B"].Color);
        Assert.Equal(3, s.Custom["B"].Bands.Count);
    }

    [Fact]
    public void Normalize_con_Custom_nulo_lo_deja_vacio()
    {
        var s = new LightingSettings { Custom = null! };
        s.Normalize();
        Assert.Empty(s.Custom);
    }

    [Fact]
    public void Normalize_conserva_personalizados_de_dispositivos_ausentes()
    {
        var s = new LightingSettings();
        s.Customize("Desconectado|9");
        s.Normalize();
        Assert.True(s.IsCustom("Desconectado|9"));
    }

    [Fact]
    public void Clone_copia_los_personalizados_en_profundidad()
    {
        var s = new LightingSettings();
        s.Customize("A");
        var c = s.Clone();
        c.Custom["A"].Color = "#123456";
        c.Custom["A"].Bands[0].Color = "#123456";
        Assert.NotEqual("#123456", s.Custom["A"].Color);
        Assert.NotEqual("#123456", s.Custom["A"].Bands[0].Color);
    }

    [Fact]
    public void ColorAt_con_efecto_usa_su_modo()
    {
        var e = new LightingEffect { Mode = LightingMode.Static, Color = "#FF0000", Brightness = 100 };
        Assert.Equal(new RgbColor(255, 0, 0), LightingEffects.ColorAt(e, 0, null));
    }

    [Fact]
    public void Json_sin_Custom_de_la_primera_entrega_se_carga()
    {
        var s = JsonSerializer.Deserialize("""{"enabled":true,"mode":"Static","color":"#FF0000"}""", SettingsJson.Default.LightingSettings)!;
        s.Normalize();
        Assert.Empty(s.Custom);
        Assert.Equal(LightingMode.Static, s.EffectFor("X").Mode);
    }

    [Fact]
    public void Json_guarda_y_lee_los_personalizados()
    {
        var s = new LightingSettings();
        s.Customize("GPU|1");
        s.Custom["GPU|1"].Mode = LightingMode.Rainbow;
        var json = JsonSerializer.Serialize(s, SettingsJson.Default.LightingSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.LightingSettings)!;
        Assert.Equal(LightingMode.Rainbow, back.EffectFor("GPU|1").Mode);
        Assert.DoesNotContain("\"general\"", json);
    }
}

public sealed class LightingFrameTests
{
    [Fact]
    public void NextDelay_toma_el_mas_exigente()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(40), LightingFrame.NextDelay([new() { Mode = LightingMode.Static }, new() { Mode = LightingMode.Rainbow }]));
        Assert.Equal(TimeSpan.FromMilliseconds(40), LightingFrame.NextDelay([new() { Mode = LightingMode.Breathing }]));
        Assert.Equal(TimeSpan.FromMilliseconds(150), LightingFrame.NextDelay([new() { Mode = LightingMode.Temperature }, new() { Mode = LightingMode.Off }]));
        Assert.Equal(TimeSpan.FromSeconds(1), LightingFrame.NextDelay([new() { Mode = LightingMode.Static }]));
        Assert.Equal(TimeSpan.FromSeconds(1), LightingFrame.NextDelay([]));
    }

    [Fact]
    public void Frame_por_dispositivo_usa_su_temperatura()
    {
        var placa = new LightingEffect { Mode = LightingMode.Temperature, Source = LightingSource.Cpu, SmoothBands = false };
        var gpu = new LightingEffect { Mode = LightingMode.Temperature, Source = LightingSource.Gpu, SmoothBands = false };
        Assert.Equal(RgbColor.Parse("#22C55E", default), LightingFrame.Target(placa, 0, cpu: 40, gpu: 90));
        Assert.Equal(RgbColor.Parse("#EF4444", default), LightingFrame.Target(gpu, 0, cpu: 40, gpu: 90));
    }

    [Fact]
    public void Smooth_solo_interpola_en_Temperatura()
    {
        var a = new RgbColor(0, 0, 0);
        var b = new RgbColor(100, 100, 100);
        Assert.Equal(b, LightingFrame.Smooth(LightingMode.Static, a, b));
        Assert.Equal(a.Lerp(b, 0.2), LightingFrame.Smooth(LightingMode.Temperature, a, b));
        Assert.NotEqual(b, LightingFrame.Smooth(LightingMode.Temperature, a, b));
        Assert.Equal(b, LightingFrame.Smooth(LightingMode.Temperature, null, b));
    }
}

public sealed class LightingCloneNullTests
{
    [Fact]
    public void Clone_tolera_Custom_nulo_y_entradas_nulas()
    {
        var a = new LightingSettings { Custom = null! };
        Assert.Empty(a.Clone().Custom);
        var b = new LightingSettings { Custom = new() { ["x"] = null!, ["y"] = new LightingEffect() } };
        Assert.Equal(["y"], b.Clone().Custom.Keys.ToArray());
    }
}

public sealed class OpenRgbModesAndProfilesTests
{
    [Fact]
    public void Lee_todos_los_campos_de_un_modo()
    {
        var device = OpenRgbProtocol.ParseController(0, OpenRgbProtocolTests.FakeController(4), 4);
        var mode = device.Modes[1];

        Assert.Equal("Static", mode.Name);
        Assert.Equal(32u, mode.Flags);
        Assert.True(mode.HasPerLedColor);
        Assert.False(mode.HasSpeed);
        Assert.Equal(0u, mode.BrightnessMin);
        Assert.Equal(100u, mode.BrightnessMax);
        Assert.Equal(1u, mode.ColorsMin);
        Assert.Equal(1u, mode.ColorsMax);
        Assert.Equal(100u, mode.Brightness);
        Assert.Equal(1u, mode.ColorMode);
        Assert.Equal([new RgbColor(255, 0, 0)], mode.Colors!);
    }

    [Fact]
    public void Sin_brillo_en_el_protocolo_antiguo_el_brillo_queda_a_cero()
    {
        var mode = OpenRgbProtocol.ParseController(0, OpenRgbProtocolTests.FakeController(2), 2).Modes[1];
        Assert.Equal(0u, mode.BrightnessMax);
        Assert.Equal(0u, mode.Brightness);
        Assert.Equal(1u, mode.ColorMode);
    }

    [Theory]
    [InlineData(4u, 71)]
    [InlineData(2u, 59)]
    public void La_orden_de_cambiar_de_modo_cuenta_su_tamano_y_repite_el_modo_de_la_lista(uint version, int expectedSize)
    {
        byte[] data = OpenRgbProtocolTests.FakeController(version);
        var mode = OpenRgbProtocol.ParseController(0, data, version).Modes[1];

        var packet = OpenRgbProtocol.UpdateModeRequest(2, 1, mode, version);
        var (device, id, size) = OpenRgbProtocol.ReadHeader(packet);
        var payload = packet.AsSpan(OpenRgbProtocol.HeaderSize);

        Assert.Equal(2u, device);
        Assert.Equal(OpenRgbProtocol.UpdateMode, id);
        Assert.Equal(expectedSize, size);
        Assert.Equal((uint)expectedSize, BinaryPrimitives.ReadUInt32LittleEndian(payload));
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(payload[4..]));
        // Después del tamaño y la posición, los bytes son los mismos que el modo en la lista de dispositivos.
        Assert.True(data.AsSpan().IndexOf(payload[8..]) >= 0);
    }

    [Fact]
    public void Lee_la_lista_de_perfiles()
    {
        var bytes = new List<byte>();
        void U16(int v) { var t = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(t, (ushort)v); bytes.AddRange(t); }
        bytes.AddRange(new byte[4]); // tamaño (no se usa)
        U16(2);
        foreach (var name in new[] { "Juego", "Trabajo" })
        {
            var text = Encoding.UTF8.GetBytes(name + "\0");
            U16(text.Length);
            bytes.AddRange(text);
        }

        Assert.Equal(["Juego", "Trabajo"], OpenRgbProtocol.ParseProfileList(bytes.ToArray()));
        Assert.Throws<FormatException>(() => OpenRgbProtocol.ParseProfileList(bytes.Take(10).ToArray()));
    }

    [Fact]
    public void Cargar_un_perfil_manda_su_nombre_terminado_en_nulo()
    {
        var packet = OpenRgbProtocol.LoadProfileRequest("Juego");
        var (device, id, size) = OpenRgbProtocol.ReadHeader(packet);

        Assert.Equal(0u, device);
        Assert.Equal(OpenRgbProtocol.LoadProfile, id);
        Assert.Equal(6, size);
        Assert.Equal("Juego\0"u8.ToArray(), packet.AsSpan(OpenRgbProtocol.HeaderSize).ToArray());
        Assert.Equal(0, OpenRgbProtocol.ReadHeader(OpenRgbProtocol.ProfileListRequest()).Size);
    }
}

public sealed class HardwareEffectsTests
{
    private static OpenRgbDevice Device(params OpenRgbMode[] modes) =>
        new(0, 0, "Placa", "ASUS", "", "loc", "", 0, modes, [], 4);

    private static LightingEffect Effect(int speed = 5, int brightness = 100, string color = "#FF0000") =>
        new() { Mode = LightingMode.Hardware, Speed = speed, Brightness = brightness, Color = color };

    [Fact]
    public void Ofrece_todos_los_modos_menos_Direct_y_los_busca_sin_distinguir_mayusculas()
    {
        var device = Device(new OpenRgbMode("Direct", 0xFFFF, 0), new OpenRgbMode("Rainbow Wave", 3, 0), new OpenRgbMode("Breathing", 2, 0));

        Assert.Equal(["Rainbow Wave", "Breathing"], HardwareEffects.ModeNames(device));
        Assert.Equal(2, HardwareEffects.Find(device, "breathing")?.Index);
        Assert.Null(HardwareEffects.Find(device, "Direct"));
        Assert.Null(HardwareEffects.Find(device, "No existe"));
        Assert.Null(HardwareEffects.Find(device, null));
    }

    [Fact]
    public void La_velocidad_se_reparte_entre_el_minimo_y_el_maximo_del_modo()
    {
        var mode = new OpenRgbMode("Rainbow", 1, OpenRgbMode.FlagSpeed, SpeedMin: 0, SpeedMax: 100);

        Assert.Equal(0u, HardwareEffects.Configure(mode, Effect(speed: 1)).Mode.Speed);
        Assert.Equal(44u, HardwareEffects.Configure(mode, Effect(speed: 5)).Mode.Speed);
        Assert.Equal(100u, HardwareEffects.Configure(mode, Effect(speed: 10)).Mode.Speed);
    }

    [Fact]
    public void Un_rango_de_velocidad_invertido_tambien_va_de_lento_a_rapido()
    {
        var mode = new OpenRgbMode("Rainbow", 1, OpenRgbMode.FlagSpeed, SpeedMin: 255, SpeedMax: 0);

        Assert.Equal(255u, HardwareEffects.Configure(mode, Effect(speed: 1)).Mode.Speed);
        Assert.Equal(0u, HardwareEffects.Configure(mode, Effect(speed: 10)).Mode.Speed);
    }

    [Fact]
    public void Sin_velocidad_propia_se_deja_la_que_tiene()
    {
        var mode = new OpenRgbMode("Static", 1, 0, SpeedMin: 0, SpeedMax: 100, Speed: 7);
        Assert.Equal(7u, HardwareEffects.Configure(mode, Effect(speed: 10)).Mode.Speed);
    }

    [Fact]
    public void El_brillo_va_al_modo_si_lo_tiene_y_si_no_se_aplica_al_color()
    {
        var withBrightness = new OpenRgbMode("A", 1, OpenRgbMode.FlagBrightness | OpenRgbMode.FlagModeSpecificColor,
            BrightnessMin: 0, BrightnessMax: 200, ColorsMin: 1, ColorsMax: 1);
        var a = HardwareEffects.Configure(withBrightness, Effect(brightness: 50));
        Assert.Equal(100u, a.Mode.Brightness);
        Assert.Equal([new RgbColor(255, 0, 0)], a.Mode.Colors!);

        var without = new OpenRgbMode("B", 2, OpenRgbMode.FlagModeSpecificColor, ColorsMin: 1, ColorsMax: 1);
        var b = HardwareEffects.Configure(without, Effect(brightness: 50));
        Assert.Equal([new RgbColor(128, 0, 0)], b.Mode.Colors!);
    }

    [Fact]
    public void Color_del_modo_con_el_numero_de_colores_que_pide()
    {
        var mode = new OpenRgbMode("Dos colores", 1, OpenRgbMode.FlagModeSpecificColor, ColorsMin: 2, ColorsMax: 4);
        var result = HardwareEffects.Configure(mode, Effect());

        Assert.Equal(OpenRgbMode.ColorModeModeSpecific, result.Mode.ColorMode);
        Assert.Equal(2, result.Mode.Colors!.Length);
        Assert.Null(result.LedColor);
    }

    [Fact]
    public void Los_modos_por_LED_mandan_el_color_aparte()
    {
        var mode = new OpenRgbMode("Static", 1, OpenRgbMode.FlagPerLedColor);
        var result = HardwareEffects.Configure(mode, Effect(color: "#00FF00"));

        Assert.Equal(OpenRgbMode.ColorModePerLed, result.Mode.ColorMode);
        Assert.Empty(result.Mode.Colors!);
        Assert.Equal(new RgbColor(0, 255, 0), result.LedColor);
    }

    [Fact]
    public void Color_aleatorio_o_ninguno_segun_lo_que_admite_el_modo()
    {
        var random = HardwareEffects.Configure(new OpenRgbMode("Random", 1, OpenRgbMode.FlagRandomColor), Effect());
        Assert.Equal(OpenRgbMode.ColorModeRandom, random.Mode.ColorMode);

        var none = HardwareEffects.Configure(new OpenRgbMode("Rainbow", 1, OpenRgbMode.FlagSpeed), Effect());
        Assert.Equal(0u, none.Mode.ColorMode);
        Assert.Null(none.LedColor);
    }

    [Fact]
    public void La_clave_cambia_solo_cuando_cambia_lo_que_se_envia()
    {
        var mode = new OpenRgbMode("Rainbow", 1, OpenRgbMode.FlagSpeed | OpenRgbMode.FlagPerLedColor, SpeedMin: 0, SpeedMax: 100);

        string a = HardwareEffects.Configure(mode, Effect(speed: 5)).Key;
        Assert.Equal(a, HardwareEffects.Configure(mode, Effect(speed: 5)).Key);
        Assert.NotEqual(a, HardwareEffects.Configure(mode, Effect(speed: 6)).Key);
        Assert.NotEqual(a, HardwareEffects.Configure(mode, Effect(speed: 5, color: "#0000FF")).Key);
    }
}

public sealed class LightingHardwareSettingsTests
{
    [Fact]
    public void Hardware_no_sale_en_los_modos_generales_y_sin_modo_conocido_queda_en_color_fijo()
    {
        Assert.DoesNotContain(LightingMode.Hardware, LightingEffects.GeneralModes);
        Assert.Equal(5, LightingEffects.GeneralModes.Length);
        var effect = new LightingEffect { Mode = LightingMode.Hardware, Color = "#112233", Brightness = 100 };
        Assert.Equal(new RgbColor(0x11, 0x22, 0x33), LightingEffects.ColorAt(effect, 0, null));
        Assert.Equal("Del dispositivo", LightingEffects.ModeName(LightingMode.Hardware));
    }

    [Fact]
    public void El_modo_del_dispositivo_y_el_perfil_se_copian_y_se_limpian()
    {
        var settings = new LightingSettings { RestoreProfile = "  Juego  " };
        settings.Custom["k"] = new LightingEffect { Mode = LightingMode.Hardware, HardwareMode = " Rainbow Wave " };
        settings.HardwareMode = "";

        var copy = settings.Clone();
        Assert.Equal("  Juego  ", copy.RestoreProfile);
        Assert.Equal(" Rainbow Wave ", copy.Custom["k"].HardwareMode);

        copy.Normalize();
        Assert.Equal("Juego", copy.RestoreProfile);
        Assert.Equal("Rainbow Wave", copy.Custom["k"].HardwareMode);
        Assert.Null(copy.HardwareMode);
        Assert.Equal(LightingMode.Hardware, copy.Custom["k"].Mode);
    }

    [Fact]
    public void Un_nombre_vacio_o_absurdamente_largo_se_descarta()
    {
        var settings = new LightingSettings { RestoreProfile = new string('x', 500) };
        settings.Normalize();
        Assert.Null(settings.RestoreProfile);
        Assert.Null(LightingSettings.CleanName("   "));
    }

    [Fact]
    public void Los_ajustes_nuevos_viajan_en_JSON_y_un_JSON_antiguo_sigue_valiendo()
    {
        var settings = new LightingSettings { RestoreProfile = "Juego" };
        settings.Custom["k"] = new LightingEffect { Mode = LightingMode.Hardware, HardwareMode = "Breathing" };

        string json = JsonSerializer.Serialize(settings, SettingsJson.Default.LightingSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.LightingSettings)!;
        Assert.Equal("Juego", back.RestoreProfile);
        Assert.Equal("Breathing", back.Custom["k"].HardwareMode);

        var old = JsonSerializer.Deserialize("""{"enabled":true,"mode":"Static"}""", SettingsJson.Default.LightingSettings)!;
        Assert.Null(old.RestoreProfile);
        Assert.Null(old.HardwareMode);
    }
}

public sealed class LightingStatusHardwareTests
{
    [Fact]
    public void El_estado_lleva_los_perfiles_y_los_efectos_de_cada_dispositivo()
    {
        var status = new LightingStatus(true, null,
            [new LightingDeviceInfo("k", "ASUS TUF", "Placa base", 3, 30, true, true, HardwareModes: ["Breathing", "Rainbow Wave"])],
            new LightingSettings(), Profiles: ["Juego", "Trabajo"]);

        string json = JsonSerializer.Serialize(status, AetherventsJson.Default.LightingStatus);
        var back = JsonSerializer.Deserialize(json, AetherventsJson.Default.LightingStatus)!;

        Assert.Equal(["Juego", "Trabajo"], back.Profiles!);
        Assert.Equal(["Breathing", "Rainbow Wave"], back.Devices[0].HardwareModes!);
    }
}

public sealed class TemperatureBandsEditingTests
{
    private static TemperatureBand B(float? upTo, string color) => new() { UpTo = upTo, Color = color };

    [Fact]
    public void Con_tramos_estrechos_la_mezcla_no_se_pisa_y_el_color_no_salta()
    {
        // El tramo del medio solo mide 4 °C: la mezcla se acorta a la mitad de cada tramo vecino.
        var bands = new[] { B(40, "#FF0000"), B(44, "#00FF00"), B(null, "#0000FF") };

        Assert.Equal(2f, LightingEffects.BlendHalfWidthAt(bands, 0));
        Assert.Equal(2f, LightingEffects.BlendHalfWidthAt(bands, 1));
        Assert.Equal(new RgbColor(0, 255, 0), LightingEffects.ForTemperature(bands, 42f, smooth: true));

        // Sin saltos: cada décima de grado cambia el color poco.
        var previous = LightingEffects.ForTemperature(bands, 30f, true);
        for (float t = 30.1f; t <= 60f; t += 0.1f)
        {
            var current = LightingEffects.ForTemperature(bands, t, true);
            Assert.InRange(Math.Abs(current.R - previous.R) + Math.Abs(current.G - previous.G) + Math.Abs(current.B - previous.B), 0, 140);
            previous = current;
        }
    }

    [Fact]
    public void Dos_limites_iguales_o_pegados_al_minimo_no_mezclan()
    {
        var bands = new[] { B(20, "#FF0000"), B(null, "#00FF00") };
        Assert.Equal(0f, LightingEffects.BlendHalfWidthAt(bands, 0));
        Assert.Equal(new RgbColor(0, 255, 0), LightingEffects.ForTemperature(bands, 20f, smooth: true));
        Assert.Equal(0f, LightingEffects.BlendHalfWidthAt(bands, 5));
    }

    [Fact]
    public void Anadir_un_tramo_parte_el_hueco_mas_ancho_con_un_color_intermedio()
    {
        var result = LightingSettings.AddBand(LightingSettings.DefaultBands())!;

        Assert.Equal([40f, 60f, 80f, null], result.Select(b => b.UpTo).ToArray());
        // Entre el verde de este tramo y el del siguiente (aquí, el mismo verde porque es el primero).
        Assert.Equal("#22C55E", result[0].Color);
        Assert.Equal("#22C55E", result[1].Color);
    }

    [Fact]
    public void El_tramo_nuevo_queda_entre_los_colores_de_sus_vecinos()
    {
        var bands = new[] { B(40, "#000000"), B(100, "#FFFFFF"), B(null, "#FF0000") };
        var result = LightingSettings.AddBand(bands)!;

        // El hueco más ancho es el de 40 a 100 (60 °C): el límite nuevo va en el 70.
        Assert.Equal([40f, 70f, 100f, null], result.Select(b => b.UpTo).ToArray());
        Assert.Equal("#808080", result[1].Color);
    }

    [Fact]
    public void No_se_añade_si_ya_hay_el_maximo_de_tramos()
    {
        var full = Enumerable.Range(0, LightingSettings.MaxBands - 1).Select(i => B(30 + i * 10, "#22C55E")).Append(B(null, "#EF4444")).ToArray();

        Assert.Equal(LightingSettings.MaxBands, full.Length);
        Assert.Null(LightingSettings.AddBand(full));
        Assert.NotNull(LightingSettings.AddBand(full.Take(full.Length - 2).Append(full[^1])));
    }
}

public sealed class LightingAllDevicesTests
{
    [Fact]
    public void SetAllMode_cambia_el_modo_de_todos_y_conserva_sus_colores()
    {
        var s = new LightingSettings { Mode = LightingMode.Static, Color = "#112233" };
        s.Custom["A"] = new LightingEffect { Mode = LightingMode.Breathing, Color = "#AA0000" };
        s.Custom["B"] = new LightingEffect { Mode = LightingMode.Hardware, Color = "#00BB00", HardwareMode = "Rainbow Wave" };

        s.SetAllMode(LightingMode.Rainbow);

        Assert.Equal(LightingMode.Rainbow, s.Mode);
        Assert.Equal(LightingMode.Rainbow, s.EffectFor("A").Mode);
        Assert.Equal(LightingMode.Rainbow, s.EffectFor("B").Mode);
        Assert.Equal("#AA0000", s.EffectFor("A").Color);
        Assert.Equal("#00BB00", s.EffectFor("B").Color);
    }

    [Fact]
    public void SetAllMode_no_aplica_el_modo_del_dispositivo()
    {
        var s = new LightingSettings { Mode = LightingMode.Static };
        s.SetAllMode(LightingMode.Hardware);
        Assert.Equal(LightingMode.Static, s.Mode);
    }

    [Fact]
    public void ApplyToAll_copia_el_ajuste_a_cada_dispositivo()
    {
        var s = new LightingSettings();
        s.Custom["Vieja"] = new LightingEffect { Mode = LightingMode.Off };
        var effect = new LightingEffect { Mode = LightingMode.Breathing, Color = "#123456", Brightness = 40, Speed = 7 };

        s.ApplyToAll(effect, ["A", "B"]);

        foreach (var key in new[] { "A", "B" })
        {
            Assert.True(s.IsCustom(key));
            Assert.Equal(LightingMode.Breathing, s.EffectFor(key).Mode);
            Assert.Equal("#123456", s.EffectFor(key).Color);
            Assert.Equal(40, s.EffectFor(key).Brightness);
        }
        // Cada dispositivo recibe su propia copia.
        s.Custom["A"].Color = "#FFFFFF";
        Assert.Equal("#123456", s.Custom["B"].Color);
        Assert.Equal(LightingMode.Breathing, s.Mode);
        // Los que no se nombran no cambian.
        Assert.Equal(LightingMode.Off, s.Custom["Vieja"].Mode);
    }

    [Fact]
    public void ApplyToAll_con_efecto_del_dispositivo_solo_lo_da_a_quien_lo_tiene()
    {
        var s = new LightingSettings();
        var effect = new LightingEffect { Mode = LightingMode.Hardware, Color = "#0000FF", HardwareMode = "Spectrum Cycle" };

        s.ApplyToAll(effect, ["Placa", "Memoria"], key => key == "Placa");

        Assert.Equal(LightingMode.Hardware, s.EffectFor("Placa").Mode);
        Assert.Equal("Spectrum Cycle", s.EffectFor("Placa").HardwareMode);
        Assert.Equal(LightingMode.Static, s.EffectFor("Memoria").Mode);
        Assert.Equal("#0000FF", s.EffectFor("Memoria").Color);
        Assert.Equal(LightingMode.Static, s.Mode);
    }
}

public class OpenRgbLocatorTests
{
    [Fact]
    public void El_OpenRGB_del_instalador_esta_junto_a_la_carpeta_de_la_aplicacion()
    {
        string app = Path.Combine(Path.GetTempPath(), "Aethervents", "Aplicacion");

        Assert.Equal(Path.Combine(Path.GetTempPath(), "Aethervents", "OpenRGB", "OpenRGB.exe"),
            Lighting.OpenRgbLocator.Bundled(app));
    }

    [Fact]
    public void Primero_la_ruta_guardada_si_existe()
    {
        Assert.Equal("guardado.exe", Lighting.OpenRgbLocator.Choose("guardado.exe", "incluido.exe", _ => true));
    }

    [Fact]
    public void Sin_ruta_guardada_valida_usa_el_incluido()
    {
        Assert.Equal("incluido.exe", Lighting.OpenRgbLocator.Choose(null, "incluido.exe", p => p == "incluido.exe"));
        Assert.Equal("incluido.exe", Lighting.OpenRgbLocator.Choose("borrado.exe", "incluido.exe", p => p == "incluido.exe"));
    }

    [Fact]
    public void Sin_ninguno_devuelve_null()
    {
        Assert.Null(Lighting.OpenRgbLocator.Choose(null, "incluido.exe", _ => false));
    }

    [Fact]
    public void Aethervents_abre_OpenRGB_sin_ventana_ni_icono()
    {
        // «--startminimized» implica la interfaz y deja el icono en la bandeja; solo «--server» corre sin interfaz.
        string args = Lighting.OpenRgbLocator.Arguments(visible: false, alreadyRunning: false);

        Assert.Equal("--server", args);
        Assert.DoesNotContain("--startminimized", args);
        Assert.DoesNotContain("--gui", args);
    }

    [Fact]
    public void Abrir_OpenRGB_a_peticion_muestra_su_ventana()
    {
        // Sin otro OpenRGB: ventana con su servidor. Con el oculto ya en marcha: solo la ventana, que se conecta a él
        // (dos servidores a la vez pelearían por el puerto 6742).
        Assert.Equal("--server --gui", Lighting.OpenRgbLocator.Arguments(visible: true, alreadyRunning: false));
        Assert.Equal("", Lighting.OpenRgbLocator.Arguments(visible: true, alreadyRunning: true));
    }
}
