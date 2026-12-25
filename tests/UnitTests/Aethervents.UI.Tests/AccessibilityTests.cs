using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Aethervents.Core.Settings;
using static Aethervents.UI.Tests.WpfHost;

namespace Aethervents.UI.Tests;

/// <summary>C3: todo lo que se puede usar tiene un nombre que el Narrador puede leer y se ve dónde está el foco.</summary>
public class AccessibilityTests
{
    private static bool IsControl(Control c) => c is ButtonBase or ComboBox or Slider or TextBox or ListBoxItem;

    /// <summary>Sin nombre, un icono suelto o el nombre de una clase no le dicen nada a nadie.</summary>
    private static bool IsUseful(string? name) => !string.IsNullOrWhiteSpace(name)
        && !name.Any(c => c is >= '\uE000' and <= '\uF8FF') && !name.Contains("Aethervents.", StringComparison.Ordinal) && !name.Contains("System.", StringComparison.Ordinal);

    private static string Describe(Control c) => $"{c.GetType().Name} [{c.DataContext?.GetType().Name}] tooltip «{c.ToolTip}» comando "
        + ((c as ButtonBase)?.GetBindingExpression(ButtonBase.CommandProperty)?.ParentBinding.Path?.Path ?? "—")
        + " valor " + ((c as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path?.Path
            ?? (c as Slider)?.GetBindingExpression(RangeBase.ValueProperty)?.ParentBinding.Path?.Path
            ?? (c as ToggleButton)?.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Path?.Path
            ?? (c as ComboBox)?.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.ParentBinding.Path?.Path ?? "—");

    [Fact]
    public void Todos_los_controles_tienen_nombre_y_foco_visible() => Run(() =>
    {
        var bad = new SortedSet<string>(StringComparer.Ordinal);
        int seen = 0;
        Screens.Visit(1240, 900, AppTheme.Dark, (window, screen) =>
        {
            foreach (var control in Find<Control>(window).Where(c => c.IsVisible && c.Focusable && IsControl(c)))
            {
                seen++;
                string? name = UIElementAutomationPeer.CreatePeerForElement(control)?.GetName();
                if (!IsUseful(name))
                    bad.Add($"NOMBRE {Describe(control)} → «{name}» ({screen})");
                if (control is not TextBox && control.FocusVisualStyle is null)
                    bad.Add($"FOCO {Describe(control)} ({screen})");
            }
        });
        Assert.True(seen > 200, $"Solo se han visto {seen} controles.");
        Assert.True(bad.Count == 0, bad.Count + " fallos:\n" + string.Join("\n", bad));
    });
}
