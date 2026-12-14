using System.Text.Json;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Profiles;

namespace Aethervents.Core.Tests;

public sealed class ProfileDataTests
{
    private static Profile P(string id, string name = "P") => new() { Id = id, Name = name };
    private static GameRule R(string exe, string profileId) => new() { Exe = exe, ProfileId = profileId };

    [Fact]
    public void NormalizeExe_quita_ruta_pone_extension_y_minusculas()
    {
        Assert.Equal("eldenring.exe", GameRule.NormalizeExe(@"C:\Juegos\Elden Ring\EldenRing.exe"));
        Assert.Equal("cs2.exe", GameRule.NormalizeExe("CS2"));
        Assert.Equal("", GameRule.NormalizeExe("  "));
        Assert.Equal("", GameRule.NormalizeExe(null));
    }

    [Fact]
    public void Normalize_limita_perfiles_y_recorta_nombres()
    {
        var data = new ProfileData();
        for (int i = 0; i < 25; i++)
            data.Profiles.Add(P($"p{i}", $"Perfil {i}"));
        data.Profiles[0].Name = new string('a', 60);
        data.Profiles[1].Name = "   ";

        data.Normalize();

        Assert.Equal(ProfileLimits.MaxProfiles, data.Profiles.Count);
        Assert.Equal(ProfileLimits.MaxName, data.Profiles[0].Name.Length);
        Assert.Equal("Perfil", data.Profiles[1].Name);
    }

    [Fact]
    public void Normalize_da_id_nuevo_a_los_vacios_o_repetidos()
    {
        var data = new ProfileData { Profiles = [P("a"), P("a"), P("")] };

        data.Normalize();

        Assert.Equal(3, data.Profiles.Select(p => p.Id).Distinct().Count());
        Assert.All(data.Profiles, p => Assert.False(string.IsNullOrWhiteSpace(p.Id)));
        Assert.Equal("a", data.Profiles[0].Id);
    }

    [Fact]
    public void Normalize_quita_reglas_sin_perfil_repetidas_o_de_mas()
    {
        var data = new ProfileData { Profiles = [P("a")] };
        data.Rules.Add(R("Juego.exe", "a"));
        data.Rules.Add(R(@"D:\otro\JUEGO.EXE", "a"));
        data.Rules.Add(R("otro.exe", "no-existe"));
        data.Rules.Add(R("", "a"));
        for (int i = 0; i < 60; i++)
            data.Rules.Add(R($"j{i}.exe", "a"));

        data.Normalize();

        Assert.Equal("juego.exe", data.Rules[0].Exe);
        Assert.Single(data.Rules, r => r.Exe == "juego.exe");
        Assert.DoesNotContain(data.Rules, r => r.ProfileId == "no-existe" || r.Exe == "");
        Assert.Equal(ProfileLimits.MaxRules, data.Rules.Count);
        Assert.Equal(data.Rules.Count, data.Rules.Select(r => r.Id).Distinct().Count());
        Assert.Equal("Juego", data.Rules[0].Name);
    }

    [Fact]
    public void Normalize_pone_el_manual_en_el_primero_si_no_existe()
    {
        var data = new ProfileData { Profiles = [P("a"), P("b")], ManualProfileId = "zzz" };
        data.Normalize();
        Assert.Equal("a", data.ManualProfileId);

        var empty = new ProfileData { ManualProfileId = "zzz" };
        empty.Normalize();
        Assert.Empty(empty.Profiles);
        Assert.Null(empty.ManualProfileId);
    }

    [Fact]
    public void DeleteProfile_borra_sus_reglas_y_mueve_el_manual_al_primero()
    {
        var data = new ProfileData { Profiles = [P("a"), P("b"), P("c")], ManualProfileId = "b" };
        data.Rules.Add(R("x.exe", "b"));
        data.Rules.Add(R("y.exe", "c"));

        Assert.Null(data.DeleteProfile("b"));

        Assert.Equal(["a", "c"], data.Profiles.Select(p => p.Id));
        Assert.DoesNotContain(data.Rules, r => r.ProfileId == "b");
        Assert.Single(data.Rules);
        Assert.Equal("a", data.ManualProfileId);
    }

    [Fact]
    public void DeleteProfile_no_deja_borrar_el_ultimo_ni_uno_que_no_existe()
    {
        var data = new ProfileData { Profiles = [P("a")] };
        Assert.NotNull(data.DeleteProfile("a"));
        Assert.Single(data.Profiles);
        Assert.NotNull(data.DeleteProfile("nada"));
    }

    [Fact]
    public void DropMissingCurves_deja_en_no_cambiar_la_parte_de_ventiladores()
    {
        var gone = P("a");
        gone.Fans = new ProfileFans { CurveId = "x" };
        var bios = P("b");
        bios.Fans = new ProfileFans { CurveId = null };
        var kept = P("c");
        kept.Fans = new ProfileFans { CurveId = "y" };
        var data = new ProfileData { Profiles = [gone, bios, kept] };
        data.Restore = new ProfileSnapshot { Fans = new ProfileFans { CurveId = "x" } };

        data.DropMissingCurves(["y"]);

        Assert.Null(data.Profiles[0].Fans);
        Assert.NotNull(data.Profiles[1].Fans);
        Assert.Null(data.Profiles[1].Fans!.CurveId);
        Assert.Equal("y", data.Profiles[2].Fans!.CurveId);
        Assert.Null(data.Restore.Fans);
    }

    [Fact]
    public void Clone_es_una_copia_profunda()
    {
        var p = P("a");
        p.Fans = new ProfileFans { CurveId = "x" };
        p.Lighting = new LightingSettings { Color = "#112233" };
        var data = new ProfileData { Profiles = [p], Rules = [R("j.exe", "a")] };

        var copy = data.Clone();
        copy.Profiles[0].Name = "Otro";
        copy.Profiles[0].Fans!.CurveId = "z";
        copy.Profiles[0].Lighting!.Color = "#FFFFFF";
        copy.Rules[0].Enabled = false;

        Assert.Equal("P", data.Profiles[0].Name);
        Assert.Equal("x", data.Profiles[0].Fans!.CurveId);
        Assert.Equal("#112233", data.Profiles[0].Lighting!.Color);
        Assert.True(data.Rules[0].Enabled);
    }

    [Fact]
    public void ProfileData_ida_y_vuelta_por_SettingsJson_conserva_todo()
    {
        var p = P("a", "Juego");
        p.Fans = new ProfileFans { CurveId = null };
        p.Lighting = new LightingSettings { Enabled = true, Mode = LightingMode.Rainbow };
        var data = new ProfileData
        {
            Profiles = [p],
            Rules = [new GameRule { Id = "r1", Exe = "juego.exe", Name = "Juego", ProfileId = "a", Enabled = false }],
            ManualProfileId = "a",
            Restore = new ProfileSnapshot { Fans = new ProfileFans { CurveId = "silencio" }, Lighting = new LightingSettings() },
            RuleProfileId = "a",
            RuleName = "Juego",
        };

        string json = JsonSerializer.Serialize(data, SettingsJson.Default.ProfileData);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.ProfileData)!;

        Assert.Equal("Juego", back.Profiles[0].Name);
        Assert.NotNull(back.Profiles[0].Fans);
        Assert.Null(back.Profiles[0].Fans!.CurveId);
        Assert.Equal(LightingMode.Rainbow, back.Profiles[0].Lighting!.Mode);
        Assert.False(back.Rules[0].Enabled);
        Assert.Equal("silencio", back.Restore!.Fans!.CurveId);
        Assert.Equal("Juego", back.RuleName);
        Assert.Equal("a", back.RuleProfileId);
    }
}

public sealed class GameRuleEngineTests
{
    private static GameRule R(string id, string exe, string profileId = "p", bool enabled = true) =>
        new() { Id = id, Exe = GameRule.NormalizeExe(exe), Name = id, ProfileId = profileId, Enabled = enabled };

    [Fact]
    public void Casa_sin_importar_mayusculas_ni_extension()
    {
        var rule = R("elden", "EldenRing.exe");
        var engine = new GameRuleEngine();

        Assert.Same(rule, engine.Step(["explorer", "eldenring"], [rule]));
        Assert.Same(rule, new GameRuleEngine().Step(["ELDENRING"], [rule]));
    }

    [Fact]
    public void Manda_el_ultimo_juego_que_se_abrio_y_al_cerrarlo_vuelve_el_anterior()
    {
        var a = R("a", "a.exe");
        var b = R("b", "b.exe");
        GameRule[] rules = [a, b];
        var engine = new GameRuleEngine();

        Assert.Same(a, engine.Step(["a"], rules));
        Assert.Same(b, engine.Step(["b", "a"], rules));
        Assert.Same(b, engine.Step(["a", "b"], rules));
        Assert.Same(a, engine.Step(["a"], rules));
        Assert.Null(engine.Step([], rules));
    }

    [Fact]
    public void Varios_procesos_del_mismo_juego_cuentan_una_vez()
    {
        var a = R("a", "a.exe");
        var b = R("b", "b.exe");
        GameRule[] rules = [a, b];
        var engine = new GameRuleEngine();

        Assert.Same(a, engine.Step(["a", "a", "a"], rules));
        Assert.Same(b, engine.Step(["a", "b", "a"], rules));
        Assert.Same(a, engine.Step(["a", "a"], rules));
        Assert.Null(engine.Step(["launcher"], rules));
    }

    [Fact]
    public void Desactivar_la_regla_con_el_juego_abierto_lo_suelta()
    {
        var engine = new GameRuleEngine();
        Assert.NotNull(engine.Step(["a"], [R("a", "a.exe")]));
        Assert.Null(engine.Step(["a"], [R("a", "a.exe", enabled: false)]));
        Assert.Null(engine.Step(["a"], []));
    }

    [Fact]
    public void Plan_al_abrir_el_primer_juego_toma_foto_y_aplica() =>
        Assert.Equal(new RuleTransition(true, "p", false), GameRuleEngine.Plan(null, R("a", "a.exe"), hasSnapshot: false));

    [Fact]
    public void Plan_tras_reiniciar_con_foto_no_la_pisa() =>
        Assert.Equal(new RuleTransition(false, "p", false), GameRuleEngine.Plan(null, R("a", "a.exe"), hasSnapshot: true));

    [Fact]
    public void Plan_al_cambiar_de_juego_aplica_el_nuevo() =>
        Assert.Equal(new RuleTransition(false, "q", false), GameRuleEngine.Plan(R("a", "a.exe"), R("b", "b.exe", "q"), hasSnapshot: true));

    [Fact]
    public void Plan_con_el_mismo_juego_no_hace_nada()
    {
        var a = R("a", "a.exe");
        Assert.Equal(default, GameRuleEngine.Plan(a, a, hasSnapshot: true));
    }

    [Fact]
    public void Plan_al_cerrar_el_ultimo_vuelve_a_la_foto() =>
        Assert.Equal(new RuleTransition(false, null, true), GameRuleEngine.Plan(R("a", "a.exe"), null, hasSnapshot: true));

    [Fact]
    public void Plan_tras_reiniciar_sin_juegos_vuelve_a_la_foto() =>
        Assert.Equal(new RuleTransition(false, null, true), GameRuleEngine.Plan(null, null, hasSnapshot: true));

    [Fact]
    public void Plan_sin_juegos_ni_foto_no_hace_nada() =>
        Assert.Equal(default, GameRuleEngine.Plan(null, null, hasSnapshot: false));
}

public sealed class ProfileIpcTests
{
    private static T RoundTrip<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(value, info), info)!;

    [Fact]
    public void ProfileStatus_ida_y_vuelta()
    {
        var status = new ProfileStatus(
            [new Profile { Id = "a", Name = "Juego", Fans = new ProfileFans { CurveId = "silencio" }, Lighting = new LightingSettings { Mode = LightingMode.Rainbow } }],
            [new GameRule { Id = "r", Exe = "juego.exe", Name = "Juego", ProfileId = "a", Enabled = false }],
            InUseId: "a", RuleName: "Juego", Note: "Perfil puesto por Juego");

        var back = RoundTrip(status, AetherventsJson.Default.ProfileStatus);

        Assert.Equal("Juego", back.Profiles[0].Name);
        Assert.Equal("silencio", back.Profiles[0].Fans!.CurveId);
        Assert.Equal(LightingMode.Rainbow, back.Profiles[0].Lighting!.Mode);
        Assert.False(back.Rules[0].Enabled);
        Assert.Equal("a", back.InUseId);
        Assert.Equal("Juego", back.RuleName);
        Assert.Equal("Perfil puesto por Juego", back.Note);
    }

    [Fact]
    public void Peticiones_ida_y_vuelta()
    {
        Assert.Equal("a", RoundTrip(new ProfileApplyRequest("a"), AetherventsJson.Default.ProfileApplyRequest).Id);
        Assert.Equal("a", RoundTrip(new ProfileDeleteRequest("a"), AetherventsJson.Default.ProfileDeleteRequest).Id);

        var save = RoundTrip(new ProfileSaveRequest(null, "Silencio", IncludeFans: true, IncludeLighting: false, CaptureNow: true),
            AetherventsJson.Default.ProfileSaveRequest);
        Assert.Null(save.Id);
        Assert.Equal("Silencio", save.Name);
        Assert.True(save.IncludeFans);
        Assert.False(save.IncludeLighting);
        Assert.True(save.CaptureNow);

        var rules = RoundTrip(new ProfileRulesSetRequest([new GameRule { Exe = "a.exe", ProfileId = "p" }]),
            AetherventsJson.Default.ProfileRulesSetRequest);
        Assert.Equal("a.exe", rules.Rules[0].Exe);
    }

    [Fact]
    public void ProfileStatus_con_reglas_de_temperatura_ida_y_vuelta()
    {
        var status = new ProfileStatus([], [], null, "temperatura de la gráfica (75 °C)", null,
            [new TemperatureRule { Id = "t", Source = LightingSource.Gpu, LimitC = 75, ProfileId = "a", Enabled = false }]);

        var back = RoundTrip(status, AetherventsJson.Default.ProfileStatus);

        Assert.Equal(LightingSource.Gpu, back.TemperatureRules![0].Source);
        Assert.Equal(75f, back.TemperatureRules[0].LimitC);
        Assert.False(back.TemperatureRules[0].Enabled);
        Assert.Equal("a", back.TemperatureRules[0].ProfileId);
    }

    [Fact]
    public void ProfileStatus_sin_reglas_de_temperatura_sigue_valiendo()
    {
        var status = new ProfileStatus([], [], null, null, null);
        Assert.Null(status.TemperatureRules);
        Assert.Null(RoundTrip(status, AetherventsJson.Default.ProfileStatus).TemperatureRules);
    }

    [Fact]
    public void ProfileTempRulesSetRequest_ida_y_vuelta()
    {
        var back = RoundTrip(new ProfileTempRulesSetRequest([new TemperatureRule { Id = "t", LimitC = 65, ProfileId = "p" }]),
            AetherventsJson.Default.ProfileTempRulesSetRequest);
        Assert.Equal(65f, back.Rules[0].LimitC);
        Assert.Equal("p", back.Rules[0].ProfileId);
        Assert.Equal("profiles.temp.set", IpcMessageTypes.ProfilesTemp);
    }

    [Fact]
    public void Los_tipos_de_mensaje_tienen_nombre_propio()
    {
        string[] types =
        [
            IpcMessageTypes.ProfilesStatus, IpcMessageTypes.ProfilesApply, IpcMessageTypes.ProfilesSave,
            IpcMessageTypes.ProfilesDelete, IpcMessageTypes.ProfilesRules,
        ];
        Assert.Equal(["profiles.status", "profiles.apply", "profiles.save", "profiles.delete", "profiles.rules.set"], types);
    }
}

public sealed class TemperatureRuleDataTests
{
    private static Profile P(string id) => new() { Id = id, Name = id };

    private static TemperatureRule T(string id, string profileId, float limit = 80, LightingSource source = LightingSource.Max) =>
        new() { Id = id, ProfileId = profileId, LimitC = limit, Source = source };

    [Fact]
    public void Describe_dice_la_fuente_y_el_limite()
    {
        Assert.Equal("temperatura de la gráfica (75 °C)", T("a", "p", 75, LightingSource.Gpu).Describe());
        Assert.Equal("temperatura del procesador (80 °C)", T("a", "p", 80, LightingSource.Cpu).Describe());
        Assert.Equal("temperatura más alta (70 °C)", T("a", "p", 70, LightingSource.Max).Describe());
    }

    [Fact]
    public void ToActiveRule_copia_perfil_y_pone_un_id_propio()
    {
        var active = T("t1", "p", 75, LightingSource.Gpu).ToActiveRule();

        Assert.Equal("temp:t1", active.Id);
        Assert.Equal("p", active.ProfileId);
        Assert.Equal("temperatura de la gráfica (75 °C)", active.Name);
        Assert.Equal("", active.Exe);
    }

    [Fact]
    public void Normalize_ajusta_limites_ids_perfiles_y_maximo()
    {
        var data = new ProfileData { Profiles = [P("a")] };
        data.TemperatureRules.Add(T("x1", "a", 10));
        data.TemperatureRules.Add(T("x2", "a", 500));
        data.TemperatureRules.Add(T("x3", "a", float.NaN));
        data.TemperatureRules.Add(T("", "a"));
        data.TemperatureRules.Add(T("x1", "a"));
        data.TemperatureRules.Add(T("x4", "no-existe"));
        data.TemperatureRules.Add(new TemperatureRule { Id = "x5", ProfileId = "a", Source = (LightingSource)99 });

        data.Normalize();

        Assert.Equal(40f, data.TemperatureRules[0].LimitC);
        Assert.Equal(100f, data.TemperatureRules[1].LimitC);
        Assert.Equal(80f, data.TemperatureRules[2].LimitC);
        Assert.DoesNotContain(data.TemperatureRules, r => r.ProfileId == "no-existe");
        Assert.Equal(data.TemperatureRules.Count, data.TemperatureRules.Select(r => r.Id).Distinct().Count());
        Assert.All(data.TemperatureRules, r => Assert.False(string.IsNullOrWhiteSpace(r.Id)));
        Assert.Contains(data.TemperatureRules, r => r.Id == "x5" && r.Source == LightingSource.Max);

        var many = new ProfileData { Profiles = [P("a")] };
        for (int i = 0; i < 15; i++)
            many.TemperatureRules.Add(T($"r{i}", "a", 50 + i));
        many.Normalize();
        Assert.Equal(TemperatureRuleLimits.MaxRules, many.TemperatureRules.Count);
    }

    [Fact]
    public void DeleteProfile_borra_tambien_sus_reglas_de_temperatura()
    {
        var data = new ProfileData { Profiles = [P("a"), P("b")] };
        data.TemperatureRules.Add(T("t1", "b"));
        data.TemperatureRules.Add(T("t2", "a"));

        Assert.Null(data.DeleteProfile("b"));

        Assert.Equal(["t2"], data.TemperatureRules.Select(r => r.Id));
    }

    [Fact]
    public void Clone_copia_las_reglas_y_el_json_las_conserva()
    {
        var data = new ProfileData { Profiles = [P("a")] };
        data.TemperatureRules.Add(new TemperatureRule { Id = "t1", ProfileId = "a", Source = LightingSource.Gpu, LimitC = 75, Enabled = false });

        var copy = data.Clone();
        copy.TemperatureRules[0].LimitC = 99;
        Assert.Equal(75f, data.TemperatureRules[0].LimitC);

        string json = JsonSerializer.Serialize(data, SettingsJson.Default.ProfileData);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.ProfileData)!;
        Assert.Equal(LightingSource.Gpu, back.TemperatureRules[0].Source);
        Assert.Equal(75f, back.TemperatureRules[0].LimitC);
        Assert.False(back.TemperatureRules[0].Enabled);
        Assert.Equal("a", back.TemperatureRules[0].ProfileId);
    }
}

public sealed class TemperatureRuleEngineTests
{
    private static TemperatureRule Gpu(float limit = 75, string id = "g", string profile = "p", bool enabled = true) =>
        new() { Id = id, Source = LightingSource.Gpu, LimitC = limit, ProfileId = profile, Enabled = enabled };

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // Deja la regla activa: 80 °C durante 10 s. Devuelve el instante siguiente.
    private static double Activate(TemperatureRuleEngine engine, TemperatureRule rule)
    {
        engine.Step(null, 80, [rule], S(0));
        Assert.Same(rule, engine.Step(null, 80, [rule], S(10)));
        return 11;
    }

    [Fact]
    public void No_salta_con_un_pico_corto()
    {
        var rule = Gpu();
        var engine = new TemperatureRuleEngine();

        Assert.Null(engine.Step(null, 80, [rule], S(0)));
        Assert.Null(engine.Step(null, 80, [rule], S(5)));
        Assert.Null(engine.Step(null, 60, [rule], S(6)));
        Assert.Null(engine.Step(null, 80, [rule], S(7)));
        Assert.Null(engine.Step(null, 80, [rule], S(16)));
        Assert.Same(rule, engine.Step(null, 80, [rule], S(17)));
    }

    [Fact]
    public void Salta_tras_diez_segundos_seguidos_por_encima()
    {
        var rule = Gpu();
        var engine = new TemperatureRuleEngine();

        foreach (double t in new[] { 0, 3, 6, 9 })
            Assert.Null(engine.Step(null, 80, [rule], S(t)));
        Assert.Same(rule, engine.Step(null, 80, [rule], S(10)));
    }

    [Fact]
    public void Con_exactamente_el_limite_no_cuenta_como_por_encima()
    {
        var rule = Gpu();
        var engine = new TemperatureRuleEngine();

        for (int t = 0; t <= 30; t += 3)
            Assert.Null(engine.Step(null, 75, [rule], S(t)));
    }

    [Fact]
    public void Una_vez_activa_sigue_activa_hasta_bajar_cinco_grados()
    {
        var rule = Gpu();
        var engine = new TemperatureRuleEngine();
        double t = Activate(engine, rule);

        Assert.Same(rule, engine.Step(null, 74, [rule], S(t++)));
        Assert.Same(rule, engine.Step(null, 71, [rule], S(t++)));
        Assert.Same(rule, engine.Step(null, 70.1f, [rule], S(t++)));
        Assert.Null(engine.Step(null, 70, [rule], S(t)));
    }

    [Fact]
    public void Oscilar_entre_limite_menos_cinco_y_limite_no_hace_parpadear()
    {
        var inactive = Gpu();
        var engine = new TemperatureRuleEngine();
        for (int t = 0; t < 60; t += 2)
            Assert.Null(engine.Step(null, t % 3 == 0 ? 72 : 75, [inactive], S(t)));

        var active = Gpu(id: "g2");
        var other = new TemperatureRuleEngine();
        double now = Activate(other, active);
        foreach (float temp in new[] { 72f, 74f, 75f, 71f, 75f })
            Assert.Same(active, other.Step(null, temp, [active], S(now++)));
    }

    [Fact]
    public void Sin_lectura_mantiene_el_estado()
    {
        var rule = Gpu();
        var engine = new TemperatureRuleEngine();

        // Inactiva: sin dato no empieza a contar.
        Assert.Null(engine.Step(null, null, [rule], S(0)));
        Assert.Null(engine.Step(null, null, [rule], S(30)));
        Assert.Null(engine.Step(null, 80, [rule], S(31)));
        Assert.Null(engine.Step(null, 80, [rule], S(40)));

        // Activa: sin dato sigue activa.
        Assert.Same(rule, engine.Step(null, 80, [rule], S(41)));
        Assert.Same(rule, engine.Step(null, null, [rule], S(42)));
    }

    [Fact]
    public void Desactivar_o_quitar_la_regla_la_suelta()
    {
        var rule = Gpu();
        var engine = new TemperatureRuleEngine();
        double t = Activate(engine, rule);

        Assert.Null(engine.Step(null, 80, [Gpu(enabled: false)], S(t++)));
        // Al volver a activarla hay que esperar otra vez los 10 s.
        Assert.Null(engine.Step(null, 80, [rule], S(t++)));
        Assert.Null(engine.Step(null, 80, [rule], S(t + 8)));
        Assert.Same(rule, engine.Step(null, 80, [rule], S(t + 9)));

        Assert.Null(engine.Step(null, 80, [], S(t + 10)));
    }

    [Fact]
    public void Con_varias_manda_el_limite_mas_alto()
    {
        var a = Gpu(70, "a", "pa");
        var b = Gpu(85, "b", "pb");
        var engine = new TemperatureRuleEngine();

        engine.Step(null, 90, [a, b], S(0));
        Assert.Same(b, engine.Step(null, 90, [a, b], S(10)));
        // 79 °C: b se suelta (≤ 80) y a sigue.
        Assert.Same(a, engine.Step(null, 79, [a, b], S(11)));
    }

    [Fact]
    public void La_fuente_Max_y_Cpu_usan_su_lectura()
    {
        var max = new TemperatureRule { Id = "m", Source = LightingSource.Max, LimitC = 75, ProfileId = "p" };
        var cpu = new TemperatureRule { Id = "c", Source = LightingSource.Cpu, LimitC = 75, ProfileId = "p" };

        var engine = new TemperatureRuleEngine();
        engine.Step(90, 50, [max], S(0));
        Assert.Same(max, engine.Step(90, 50, [max], S(10)));

        var other = new TemperatureRuleEngine();
        other.Step(50, 90, [cpu], S(0));
        Assert.Null(other.Step(50, 90, [cpu], S(10)));
    }
}
