using System.Globalization;

namespace Aethervents.Core.Lighting;

/// <summary>Un color de 8 bits por canal.</summary>
public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor Black => new(0, 0, 0);

    /// <summary>«#RRGGBB» (también sin «#» y con 3 cifras: «#F80»). Null si no es válido.</summary>
    public static RgbColor? TryParse(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return null;
        string s = hex.Trim().TrimStart('#');
        if (s.Length == 3)
            s = string.Concat(s.Select(c => new string(c, 2)));
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
            return null;
        return new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static RgbColor Parse(string? hex, RgbColor fallback) => TryParse(hex) ?? fallback;

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public override string ToString() => ToHex();

    /// <summary>Multiplica los tres canales (0–1).</summary>
    public RgbColor Scale(double factor)
    {
        factor = Math.Clamp(factor, 0, 1);
        return new RgbColor(Round(R * factor), Round(G * factor), Round(B * factor));
    }

    /// <summary>Mezcla lineal: 0 = este color, 1 = el otro.</summary>
    public RgbColor Lerp(RgbColor other, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new RgbColor(Round(R + (other.R - R) * t), Round(G + (other.G - G) * t), Round(B + (other.B - B) * t));
    }

    /// <summary>Tono 0–360, saturación y valor 0–1.</summary>
    public static RgbColor FromHsv(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);
        double c = value * saturation;
        double x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = value - c;
        (double r, double g, double b) = hue switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return new RgbColor(Round((r + m) * 255), Round((g + m) * 255), Round((b + m) * 255));
    }

    /// <summary>Tono 0–360, saturación y valor 0–1.</summary>
    public (double Hue, double Saturation, double Value) ToHsv()
    {
        double r = R / 255d, g = G / 255d, b = B / 255d;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0
            : max == r ? 60 * (((g - b) / d % 6 + 6) % 6)
            : max == g ? 60 * ((b - r) / d + 2)
            : 60 * ((r - g) / d + 4);
        return (h, max == 0 ? 0 : d / max, max);
    }

    private static byte Round(double v) => (byte)Math.Clamp(Math.Round(v, MidpointRounding.AwayFromZero), 0, 255);
}
