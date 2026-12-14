using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class LightingView : UserControl
{
    private readonly LightingViewModel _viewModel;

    public LightingView(LightingViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        _ = new SensorPoller(this, viewModel.RefreshAsync);
        SizeChanged += (_, _) => Adapt();
    }

    /// <summary>Con poco ancho, dispositivos y vista previa pasan debajo del ajuste general; el panel lateral no se sale.</summary>
    private void Adapt()
    {
        bool narrow = ActualWidth < 860;
        GapColumn.Width = new GridLength(narrow ? 0 : 16);
        SideColumn.Width = new GridLength(narrow ? 0 : 340);
        Grid.SetColumn(SidePanel, narrow ? 0 : 2);
        Grid.SetRow(SidePanel, narrow ? 1 : 0);
        // El panel del dispositivo ocupa casi todo el ancho que haya (hasta 960 px): con la ventana grande caben
        // los seis modos en una fila y se ven los tramos sin desplazar tanto.
        Drawer.Width = Math.Max(320, Math.Min(960, ActualWidth - 40));
    }

    private void Scrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // El fondo no toma el foco: se guarda antes lo que se esté escribiendo (p. ej. el límite de un tramo).
        (Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        _viewModel.CloseDrawerCommand.Execute(null);
    }
}
