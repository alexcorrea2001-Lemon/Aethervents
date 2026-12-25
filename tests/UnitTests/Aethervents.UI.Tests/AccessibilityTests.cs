using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Aethervents.Core.Settings;
using Aethervents.UI.Controls;
using Aethervents.UI.ViewModels;
using Aethervents.UI.Views;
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
        object ring = Application.Current.FindResource("Focus.Ring"), inside = Application.Current.FindResource("Focus.Ring.Inside");
        Screens.Visit(1240, 900, AppTheme.Dark, (window, _) =>
        {
            foreach (var control in Find<Control>(window).Where(c => c.IsVisible && c.Focusable && IsControl(c)))
            {
                seen++;
                string? name = UIElementAutomationPeer.CreatePeerForElement(control)?.GetName();
                if (!IsUseful(name))
                    bad.Add($"NOMBRE {Describe(control)} → «{name}»");
                if (control is not TextBox && control.FocusVisualStyle != ring && control.FocusVisualStyle != inside)
                    bad.Add($"FOCO {Describe(control)}");
            }
        });
        Assert.True(seen > 200, $"Solo se han visto {seen} controles.");
        Assert.True(bad.Count == 0, bad.Count + " fallos:\n" + string.Join("\n", bad));
    });

    private static void Press(UIElement target, Key key)
    {
        foreach (var routed in new[] { Keyboard.KeyDownEvent, Keyboard.KeyUpEvent })
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = routed });
        Pump();
    }

    [Fact]
    public void Una_curva_se_edita_con_el_teclado() => Run(() =>
    {
        var editor = new FanCurveEditor { IsEditable = true, Points = [new(30, 22), new(60, 50), new(90, 90)], Width = 500, Height = 240 };
        var (window, _) = Open(editor);
        Assert.True(editor.Focusable);
        Press(editor, Key.Right);
        Press(editor, Key.Up);
        Assert.Equal(new(60, 51), editor.Points![1]);
        Press(editor, Key.Insert);
        Assert.Equal(4, editor.Points.Length);
        Press(editor, Key.Delete);
        Assert.Equal(3, editor.Points.Length);
        editor.IsEditable = false;
        Assert.False(editor.Focusable);
        window.Close();
    });

    [Fact]
    public void Esc_cierra_el_panel_de_un_ventilador() => Run(() =>
    {
        using var service = new FakeService();
        var vm = new FanControlViewModel();
        var view = new FanControlView(vm);
        var (window, _) = Open(view);
        vm.ApplyStatus(FakeService.Fans);
        vm.VisibleGroups[0].ToggleEditCommand.Execute(null);
        Pump();
        Assert.True(vm.IsDrawerOpen);
        Press(Find<TextBox>(view).First(t => t.IsVisible), Key.Escape);
        Assert.False(vm.IsDrawerOpen);
        window.Close();
    });

    /// <summary>Las filas de Monitorización son botones: pulsarlas pone y quita el sensor de la gráfica.</summary>
    [Fact]
    public void Una_fila_de_Monitorizacion_se_pulsa_como_un_boton() => Run(() =>
    {
        using var service = new FakeService();
        var view = new MonitoringView(new MonitoringViewModel());
        var (window, _) = Open(view);
        Pump();
        var toggle = Find<ToggleButton>(view).First(t => t.DataContext is SensorRowViewModel { Id: "/ssd/t" });
        var row = (SensorRowViewModel)toggle.DataContext;
        bool before = row.IsSelected;
        ((IToggleProvider)new ToggleButtonAutomationPeer(toggle)).Toggle();
        Pump();
        Assert.Equal(!before, row.IsSelected);
        ((IToggleProvider)new ToggleButtonAutomationPeer(toggle)).Toggle();
        Pump();
        Assert.Equal(before, row.IsSelected);
        window.Close();
    });
}
