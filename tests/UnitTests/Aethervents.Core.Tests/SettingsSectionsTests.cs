using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

/// <summary>C7: Ajustes se ordena en bloques con título, icono y una frase.</summary>
public class SettingsSectionsTests
{
    [Fact]
    public void Hay_cinco_bloques_en_orden()
    {
        Assert.Equal(["general", "avisos", "sensores", "registro", "acerca"], SettingsSections.All.Select(s => s.Id));
    }

    [Fact]
    public void Cada_bloque_tiene_titulo_icono_y_frase()
    {
        foreach (var s in SettingsSections.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.Equal(1, s.Glyph.Length);
            Assert.EndsWith(".", s.Description);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-existe")]
    public void Un_bloque_desconocido_abre_General(string? id)
    {
        Assert.Equal(SettingsSections.General, SettingsSections.Find(id).Id);
    }

    [Fact]
    public void Encuentra_cada_bloque_por_su_nombre()
    {
        Assert.Equal("Avisos", SettingsSections.Find(SettingsSections.Alerts).Title);
    }
}
