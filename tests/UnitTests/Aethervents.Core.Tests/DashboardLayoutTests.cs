using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Json;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

public sealed class DashboardLayoutTests
{
    private static DashboardLayout Fresh()
    {
        var layout = new DashboardLayout();
        layout.Normalize();
        return layout;
    }

    [Fact]
    public void Sin_ajustes_salen_todas_en_el_orden_de_fabrica()
    {
        var layout = Fresh();

        Assert.Equal(DashboardLayout.DefaultOrder, layout.Cards.Select(c => c.Id));
        Assert.All(layout.Cards, c => Assert.True(c.Visible));
        Assert.Equal(["cpu", "gpu"], layout.VisibleIn(large: true));
        Assert.Equal(["memory", "fans", "storage", "lighting", "profile"], layout.VisibleIn(large: false));
    }

    [Fact]
    public void Normalize_quita_repetidas_y_desconocidas_y_añade_las_que_faltan()
    {
        var layout = new DashboardLayout
        {
            Cards =
            [
                new() { Id = "fans", Visible = false },
                new() { Id = "nada" },
                new() { Id = "fans" },
                new() { Id = "cpu" },
            ],
        };

        layout.Normalize();

        Assert.Equal(["fans", "cpu", "gpu", "memory", "storage", "lighting", "profile"], layout.Cards.Select(c => c.Id));
        Assert.False(layout.IsVisible("fans"));
    }

    [Fact]
    public void Ocultar_una_tarjeta_la_quita_de_su_fila()
    {
        var layout = Fresh();

        layout.SetVisible("memory", false);

        Assert.Equal(["fans", "storage", "lighting", "profile"], layout.VisibleIn(large: false));
    }

    [Fact]
    public void Mover_salta_las_tarjetas_de_la_otra_fila()
    {
        var layout = Fresh();

        Assert.False(layout.Move("memory", -1)); // arriba solo hay grandes: no se mueve
        Assert.Equal(["memory", "fans", "storage", "lighting", "profile"], layout.VisibleIn(large: false));
    }

    [Fact]
    public void Mover_cambia_el_orden_dentro_de_la_fila()
    {
        var layout = Fresh();

        Assert.True(layout.Move("storage", -1));
        Assert.True(layout.Move("storage", -1));
        Assert.False(layout.Move("storage", -1));
        Assert.True(layout.Move("gpu", -1));

        Assert.Equal(["gpu", "cpu"], layout.VisibleIn(large: true));
        Assert.Equal(["storage", "memory", "fans", "lighting", "profile"], layout.VisibleIn(large: false));
    }

    [Fact]
    public void Reset_vuelve_a_fabrica()
    {
        var layout = Fresh();
        layout.Move("storage", -1);
        layout.SetVisible("cpu", false);
        layout.ShowCharts = false;

        layout.Reset();

        Assert.Equal(DashboardLayout.DefaultOrder, layout.Cards.Select(c => c.Id));
        Assert.True(layout.IsVisible("cpu"));
        Assert.True(layout.ShowCharts);
    }

    [Fact]
    public void Se_guarda_en_ui_json_y_se_lee_igual()
    {
        var settings = new UiSettings();
        settings.Normalize();
        settings.Dashboard.SetVisible("storage", false);
        settings.Dashboard.Move("fans", -1);
        settings.Dashboard.ShowCharts = false;

        string json = JsonSerializer.Serialize(settings, SettingsJson.Default.UiSettings);
        var back = JsonSerializer.Deserialize(json, SettingsJson.Default.UiSettings)!;
        back.Normalize();

        Assert.Equal(settings.Dashboard.Cards.Select(c => (c.Id, c.Visible)), back.Dashboard.Cards.Select(c => (c.Id, c.Visible)));
        Assert.False(back.Dashboard.ShowCharts);
    }

    [Fact]
    public void Un_ui_json_antiguo_sin_Inicio_trae_el_diseño_de_fabrica()
    {
        var back = JsonSerializer.Deserialize("""{"Theme":"Dark","Dashboard":null}""", SettingsJson.Default.UiSettings)!;
        back.Normalize();

        Assert.Equal(DashboardLayout.DefaultOrder, back.Dashboard.Cards.Select(c => c.Id));
    }

    [Theory]
    [InlineData(null, "La placa decide")]
    [InlineData("silent", "Bajo ruido")]
    [InlineData("max", "Siempre al 100 %")]
    public void Texto_corto_de_las_curvas_de_serie(string? id, string expected) =>
        Assert.Equal(expected, FanCurves.ShortLabel(id));

    [Fact]
    public void Texto_corto_de_las_curvas_propias_dice_que_temperatura_miran()
    {
        Assert.Equal("Tu curva", FanCurves.ShortLabel("c1"));
        Assert.Equal("Mira GPU", FanCurves.ShortLabel("c1", FanTempSource.Gpu));
    }
}

public sealed class DashboardLightingCardTests
{
    [Fact]
    public void Normalize_anade_iluminacion_a_un_diseno_antiguo()
    {
        var l = new DashboardLayout { Cards = [new() { Id = "cpu" }, new() { Id = "gpu" }, new() { Id = "memory" }, new() { Id = "fans" }, new() { Id = "storage" }] };
        l.Normalize();
        Assert.Equal(["lighting", "profile"], l.Cards.TakeLast(2).Select(c => c.Id));
        Assert.True(l.IsVisible("lighting"));
    }

    [Fact]
    public void Iluminacion_va_en_la_fila_de_abajo()
    {
        var l = new DashboardLayout();
        l.Normalize();
        Assert.Contains("lighting", l.VisibleIn(large: false));
        Assert.DoesNotContain("lighting", l.VisibleIn(large: true));
        Assert.Equal("Iluminación", DashboardLayout.Title("lighting"));
    }

    [Fact]
    public void Un_diseño_guardado_sin_perfil_lo_recibe_visible()
    {
        var layout = new DashboardLayout
        {
            Cards = [new() { Id = "cpu" }, new() { Id = "lighting", Visible = false }],
        };

        layout.Normalize();

        Assert.True(layout.IsVisible(DashboardLayout.Profile));
        Assert.Equal("profile", layout.Cards[^1].Id);
        Assert.Equal("Perfil", DashboardLayout.Title(DashboardLayout.Profile));
    }

    [Fact]
    public void El_perfil_oculto_se_queda_oculto()
    {
        var layout = new DashboardLayout { Cards = [new() { Id = "profile", Visible = false }] };

        layout.Normalize();

        Assert.False(layout.IsVisible("profile"));
    }
}
