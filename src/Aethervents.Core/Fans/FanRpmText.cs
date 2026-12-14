using System.Globalization;

namespace Aethervents.Core.Fans;

/// <summary>
/// Cómo se muestran las RPM de un ventilador (o de un grupo). Un conector que no ha girado nunca desde que arrancó el
/// servicio es «Sin ventilador» (<see cref="NoFan"/>). Si alguna vez giró, «Parado» solo si lee 0 RPM y no recibe
/// potencia; si recibe potencia y no gira, «0 RPM» y <see cref="NotSpinning"/> (se paró a ese porcentaje).
/// </summary>
public readonly record struct FanRpmText(string Text, string Unit, bool NotSpinning, bool NoFan = false)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Texto y unidad en una sola línea («0 RPM», «Parado»).</summary>
    public string Line => Unit.Length == 0 ? Text : $"{Text} {Unit}";

    /// <param name="rpms">Lecturas del ventilador y de los unidos a él (null = sin lectura).</param>
    /// <param name="duty">Porcentaje que recibe (null si no se sabe).</param>
    /// <param name="everSpun">Si alguno de los ventiladores ha girado alguna vez desde que arrancó el servicio.</param>
    public static FanRpmText For(IReadOnlyList<float?> rpms, float? duty, bool everSpun = true)
    {
        if (rpms.All(r => r is null))
            return new("Sin sensor", "", false);
        if (rpms.All(r => r is 0f))
        {
            if (!everSpun)
                return new("Sin ventilador", "", false, NoFan: true);
            return duty is > 0 ? new("0", "RPM", true) : new("Parado", "", false);
        }
        // Sin separador de miles (4066, no 4.066).
        return new(string.Join(" · ", rpms.Select(r => r is { } v ? Math.Round(v).ToString("0", Es) : "—")), "RPM", false);
    }
}
