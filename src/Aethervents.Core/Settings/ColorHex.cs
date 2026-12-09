using System.Text.RegularExpressions;

namespace Aethervents.Core.Settings;

public static partial class ColorHex
{
    /// <summary>Devuelve true si el texto es un color #RRGGBB.</summary>
    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Pattern();
}
