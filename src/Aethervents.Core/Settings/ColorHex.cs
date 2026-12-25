using System.Text.RegularExpressions;

namespace Aethervents.Core.Settings;

public static partial class ColorHex
{
    /// <summary>Devuelve true si el texto es un color #RRGGBB.</summary>
    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#FFFFFF"] = "Blanco", ["#EF4444"] = "Rojo", ["#F97316"] = "Naranja", ["#FACC15"] = "Amarillo",
        ["#22C55E"] = "Verde", ["#14B8A6"] = "Turquesa", ["#06B6D4"] = "Cian", ["#3B82F6"] = "Azul",
        ["#6366F1"] = "Añil", ["#8B5CF6"] = "Violeta", ["#D946EF"] = "Magenta", ["#EC4899"] = "Rosa",
    };

    /// <summary>Nombre de un color rápido; de los demás, su código.</summary>
    public static string NameOf(string hex) => Names.GetValueOrDefault(hex, hex);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Pattern();
}
