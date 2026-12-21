using System.Globalization;

namespace Aethervents.Core.Sensors;

/// <summary>Texto de una frecuencia: bajo 1000 MHz enseña un decimal si lo hay (el bus: 99,8), por encima, enteros.</summary>
public static class ClockFormat
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-ES");

    public static string Text(float mhz) =>
        mhz < 1000f ? mhz.ToString("0.#", Culture) : mhz.ToString("0", Culture);
}
