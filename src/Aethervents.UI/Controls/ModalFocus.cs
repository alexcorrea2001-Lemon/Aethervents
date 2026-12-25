using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Aethervents.UI.Controls;

/// <summary>
/// Un panel que tapa la pantalla (C3): al abrirse recibe el foco, el tabulador no se sale de él, Esc lo cierra y al
/// cerrarse el foco vuelve a donde estaba.
/// </summary>
public static class ModalFocus
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive", typeof(bool), typeof(ModalFocus), new PropertyMetadata(false, OnIsActiveChanged));

    public static readonly DependencyProperty CloseCommandProperty = DependencyProperty.RegisterAttached(
        "CloseCommand", typeof(ICommand), typeof(ModalFocus));

    private static readonly DependencyProperty ReturnToProperty = DependencyProperty.RegisterAttached(
        "ReturnTo", typeof(IInputElement), typeof(ModalFocus));

    public static bool GetIsActive(DependencyObject d) => (bool)d.GetValue(IsActiveProperty);
    public static void SetIsActive(DependencyObject d, bool value) => d.SetValue(IsActiveProperty, value);
    public static ICommand? GetCloseCommand(DependencyObject d) => (ICommand?)d.GetValue(CloseCommandProperty);
    public static void SetCloseCommand(DependencyObject d, ICommand? value) => d.SetValue(CloseCommandProperty, value);

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement panel || e.NewValue is not true)
            return;
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(panel, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(panel, KeyboardNavigationMode.Contained);
        panel.IsVisibleChanged += OnVisibleChanged;
        // Sin «Preview»: un desplegable abierto dentro del panel se queda con su Esc.
        panel.KeyDown += OnKeyDown;
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var panel = (FrameworkElement)sender;
        if (e.NewValue is true)
        {
            panel.SetValue(ReturnToProperty, Keyboard.FocusedElement);
            panel.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (panel.IsVisible && !panel.IsKeyboardFocusWithin)
                    panel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            });
            return;
        }
        var back = panel.GetValue(ReturnToProperty) as UIElement;
        panel.ClearValue(ReturnToProperty);
        if (back is { IsVisible: true, IsEnabled: true })
            back.Focus();
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || GetCloseCommand((DependencyObject)sender) is not { } close || !close.CanExecute(null))
            return;
        // Antes de cerrar se guarda lo que se esté escribiendo.
        (Keyboard.FocusedElement as System.Windows.Controls.TextBox)?
            .GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        close.Execute(null);
        e.Handled = true;
    }
}
