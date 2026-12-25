using Aethervents.Core.Fans;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

/// <summary>C3: editar una curva con el teclado respeta los mismos límites que con el ratón.</summary>
public class CurveKeysTests
{
    private static readonly FanCurvePoint[] Points = [new(30, 20), new(31, 50), new(90, 100)];

    [Fact]
    public void Move_no_pasa_a_los_vecinos_ni_sale_de_los_limites()
    {
        Assert.Equal(new(30, 20), CurveKeys.Move(Points, 0, 1, 0)[0]);
        Assert.Equal(new(30, FanLimits.MinDuty), CurveKeys.Move(Points, 0, 0, -1)[0]);
        Assert.Equal(new(90, 100), CurveKeys.Move(Points, 2, 0, 1)[2]);
        Assert.Equal(new(32, 50), CurveKeys.Move(Points, 1, 1, 0)[1]);
        Assert.Equal(new(31, 51), CurveKeys.Move(Points, 1, 0, 1)[1]);
    }

    [Fact]
    public void Add_pone_un_punto_en_medio_si_cabe()
    {
        var (added, index) = CurveKeys.Add(Points, 1);
        Assert.Equal(2, index);
        Assert.Equal(new(60, 75), added[2]);
        Assert.Equal(3, CurveKeys.Add(Points, 0).Points.Count); // entre 30 y 31 no cabe
        Assert.Equal(new(60, 75), CurveKeys.Add(Points, 2).Points[2]); // en el último, hacia atrás
        var full = Enumerable.Range(0, FanCurves.MaxPoints).Select(i => new FanCurvePoint(20 + i * 10, 50)).ToArray();
        Assert.Equal(FanCurves.MaxPoints, CurveKeys.Add(full, 0).Points.Count);
    }

    [Fact]
    public void Remove_deja_al_menos_dos()
    {
        var two = CurveKeys.Remove(Points, 1);
        Assert.Equal(2, two.Count);
        Assert.Equal(2, CurveKeys.Remove(two, 0).Count);
    }

    [Fact]
    public void Los_colores_rapidos_tienen_nombre()
    {
        Assert.Equal("Rojo", ColorHex.NameOf("#ef4444"));
        Assert.Equal("#123456", ColorHex.NameOf("#123456"));
    }
}
