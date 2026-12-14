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
