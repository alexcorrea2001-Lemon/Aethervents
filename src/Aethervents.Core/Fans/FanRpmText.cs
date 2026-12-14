using System.Globalization;

namespace Aethervents.Core.Fans;

/// <summary>
/// Cómo se muestran las RPM de un ventilador (o de un grupo). «Parado» solo si lee 0 RPM y no recibe potencia; si recibe
/// potencia y no gira, se enseña «0 RPM» y <see cref="NotSpinning"/> (puede que no haya ventilador en ese conector o que
/// se pare a ese porcentaje).
/// </summary>
public readonly record struct FanRpmText(string Text, string Unit, bool NotSpinning)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Texto y unidad en una sola línea («0 RPM», «Parado»).</summary>
    public string Line => Unit.Length == 0 ? Text : $"{Text} {Unit}";

    /// <param name="rpms">Lecturas del ventilador y de los unidos a él (null = sin lectura).</param>
    /// <param name="duty">Porcentaje que recibe (null si no se sabe).</param>
    public static FanRpmText For(IReadOnlyList<float?> rpms, float? duty)
    {
        if (rpms.All(r => r is null))
            return new("Sin sensor", "", false);
        if (rpms.All(r => r is 0f))
            return duty is > 0 ? new("0", "RPM", true) : new("Parado", "", false);
        // Sin separador de miles (4066, no 4.066).
        return new(string.Join(" · ", rpms.Select(r => r is { } v ? Math.Round(v).ToString("0", Es) : "—")), "RPM", false);
    }
}
