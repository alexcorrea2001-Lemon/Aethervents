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
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        dictionaries[0] = new ResourceDictionary { Source = new Uri($"/Themes/{name}.xaml", UriKind.Relative) };

        foreach (Window window in Application.Current.Windows)
            ApplyTitleBar(window, theme);
    }

    public static void ApplyAccent(string hex)
    {
        if (!ColorHex.IsValid(hex))
            hex = UiSettings.DefaultAccent;

        var color = (Color)ColorConverter.ConvertFromString(hex);
        var resources = Application.Current.Resources;
        resources["Brush.Accent"] = Frozen(new SolidColorBrush(color));
        resources["Brush.AccentSoft"] = Frozen(new SolidColorBrush(Color.FromArgb(0x33, color.R, color.G, color.B)));
        resources["Color.Accent"] = color;
    }

    /// <summary>Pone la barra de título de Windows 11 en oscuro o claro, a juego con el tema.</summary>
    public static void ApplyTitleBar(Window window, AppTheme theme)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        int dark = theme == AppTheme.Dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int));
    }

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
