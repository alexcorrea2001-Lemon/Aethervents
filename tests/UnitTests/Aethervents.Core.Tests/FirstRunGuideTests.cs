using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Settings;
using Aethervents.Core.Setup;

namespace Aethervents.Core.Tests;

public class FirstRunGuideTests
{
    private static FanChannelInfo Ch(string id, string name, float? rpm, bool everSpun = true, string? lockReason = null,
        bool isGpu = false, string? leader = null, FanMode mode = FanMode.Bios) =>
        new(id, "rpm-" + id, name, mode, 50, 30, rpm, lockReason, EverSpun: everSpun, IsGpu: isGpu, GroupLeader: leader);

    // Como el equipo de referencia: AIO unido a Fan #2, Fan #6 bomba, tres conectores vacíos y dos de la gráfica unidos.
    private static FanStatus Reference() => new(true, null, false, false,
    [
        Ch("f1", "Fan #1", 0, everSpun: false),
        Ch("f2", "Fan #2", 737),
        Ch("f3", "Fan #3", 751, leader: "f2"),
        Ch("f4", "Fan #4", 0, everSpun: false),
        Ch("f5", "Fan #5", 449),
        Ch("f6", "Fan #6", 4066, lockReason: "Bomba"),
        Ch("f7", "Fan #7", 0, everSpun: false),
        Ch("g1", "GPU Fan 1", 529, isGpu: true),
        Ch("g2", "GPU Fan 2", 528, isGpu: true, leader: "g1"),
    ]);

    [Fact]
    public void La_primera_vez_sale_la_guia_y_despues_no()
    {
        var ui = new UiSettings();
        Assert.True(FirstRunGuide.ShouldShow(ui));
        ui.FirstRunDone = true;
        Assert.False(FirstRunGuide.ShouldShow(ui));
    }

    [Fact]
    public void Lista_un_ventilador_por_grupo_sin_los_conectores_vacios()
    {
        var fans = FirstRunGuide.Fans(Reference());

        Assert.Equal(["f2", "f5", "f6", "g1"], fans.Select(f => f.ControlId));
        Assert.Equal(["Fan #3"], fans[0].MemberNames);
        Assert.Equal("rpm-f2", fans[0].NameKey);
        Assert.True(fans[2].IsPump);
        Assert.False(fans[2].CanIdentify);
        Assert.True(fans[3].IsGpu);
        Assert.True(fans[0].CanIdentify);
    }

    [Fact]
    public void Dice_que_conectores_estan_vacios()
    {
        Assert.Equal(["Fan #1", "Fan #4", "Fan #7"], FirstRunGuide.EmptySlots(Reference()));
    }

    [Fact]
    public void El_modo_general_lo_siguen_todos_menos_la_bomba()
    {
        Assert.Equal(["f2", "f5", "g1"], FirstRunGuide.ChannelsToFollowGeneral(Reference()));
    }

    [Fact]
    public void Las_luces_se_ponen_todas_en_el_modo_elegido()
    {
        var s = new LightingSettings { Mode = LightingMode.Rainbow };
        s.Custom["placa"] = new LightingEffect { Mode = LightingMode.Off, Color = "#000000" };

        bool changed = FirstRunGuide.ApplyLights(s, FirstRunLights.Static, "#22C55E", LightingSource.Gpu);

        Assert.True(changed);
        Assert.True(s.Enabled);
        Assert.Equal(LightingMode.Static, s.Mode);
        Assert.Equal("#22C55E", s.Color);
        Assert.Equal(LightingMode.Static, s.Custom["placa"].Mode);
        Assert.Equal("#22C55E", s.Custom["placa"].Color);
        Assert.Equal(LightingSource.Gpu, s.Source);
        Assert.Equal(LightingSource.Gpu, s.Custom["placa"].Source);
    }

    [Fact]
    public void Como_estan_no_toca_las_luces()
    {
        var s = new LightingSettings { Mode = LightingMode.Rainbow, Color = "#123456" };

        Assert.False(FirstRunGuide.ApplyLights(s, FirstRunLights.Keep, "#22C55E", LightingSource.Max));
        Assert.Equal(LightingMode.Rainbow, s.Mode);
        Assert.Equal("#123456", s.Color);
    }

    [Theory]
    [InlineData(FirstRunLights.Temperature, LightingMode.Temperature)]
    [InlineData(FirstRunLights.Breathing, LightingMode.Breathing)]
    [InlineData(FirstRunLights.Rainbow, LightingMode.Rainbow)]
    [InlineData(FirstRunLights.Off, LightingMode.Off)]
    public void Cada_opcion_es_su_modo(FirstRunLights choice, LightingMode mode)
    {
        var s = new LightingSettings();
        FirstRunGuide.ApplyLights(s, choice, "#8B5CF6", LightingSource.Max);
        Assert.Equal(mode, s.Mode);
    }
}
