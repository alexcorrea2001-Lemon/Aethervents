using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Aethervents.Core.Settings;

namespace Aethervents.UI.Services;

/// <summary>Aplica el tema (oscuro o claro) y el color de acento a toda la aplicación.</summary>
public static partial class ThemeManager
{
    private const int DwmUseImmersiveDarkMode = 20;

    public static void Apply(UiSettings settings)
    {
        ApplyTheme(settings.Theme);
        ApplyAccent(settings.AccentColor);
    }

    public static void ApplyTheme(AppTheme theme)
    {
        var name = theme == AppTheme.Light ? "Light" : "Dark";
        var source = new ResourceDictionary { Source = new Uri($"/Aethervents;component/Themes/{name}.xaml", UriKind.Relative) };
        var dictionaries = Application.Current.Resources.MergedDictionaries;

        // Los colores del tema son pinceles que se cambian por dentro en vez de sustituirse. Así, las gráficas y los
        // puntos de temperatura que guardaron un pincel también cambian al momento, sin esperar a reiniciar la app.
        if (dictionaries[0] is { } live && ReferenceEquals(live[LiveMarker], LiveMarker))
        {
            foreach (var key in source.Keys)
                live[key] = Recolor(live[key], source[key]);
        }
        else
        {
            var fresh = new ResourceDictionary { [LiveMarker] = LiveMarker };
            foreach (var key in source.Keys)
                fresh[key] = Unfrozen(source[key]);
            dictionaries[0] = fresh;
        }

        foreach (Window window in Application.Current.Windows)
            ApplyTitleBar(window, theme);
    }

    public static void ApplyAccent(string hex)
    {
        if (!ColorHex.IsValid(hex))
            hex = UiSettings.DefaultAccent;

        var color = (Color)ColorConverter.ConvertFromString(hex);
        var resources = Application.Current.Resources;
        resources["Brush.Accent"] = Recolor(resources["Brush.Accent"], new SolidColorBrush(color));
        resources["Brush.AccentSoft"] = Recolor(resources["Brush.AccentSoft"], new SolidColorBrush(Color.FromArgb(0x33, color.R, color.G, color.B)));
        resources["Color.Accent"] = color;
    }

    private static readonly object LiveMarker = "Aethervents.Theme.Live";

    /// <summary>Cambia el color del pincel que ya está en uso si se puede; si no, devuelve uno nuevo.</summary>
    private static object Recolor(object? current, object next)
    {
        if (current is SolidColorBrush { IsFrozen: false } brush && next is SolidColorBrush wanted)
        {
            brush.Color = wanted.Color;
            return brush;
        }
        return Unfrozen(next);
    }

    private static object Unfrozen(object value) =>
        value is Freezable { IsFrozen: true } frozen ? frozen.Clone() : value;

    /// <summary>Pone la barra de título de Windows 11 en oscuro o claro, a juego con el tema.</summary>
    public static void ApplyTitleBar(Window window, AppTheme theme)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        int dark = theme == AppTheme.Dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
