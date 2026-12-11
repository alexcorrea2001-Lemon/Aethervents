using System.Windows.Controls;
using System.Windows.Input;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class FanControlView : UserControl
{
    private readonly FanControlViewModel _viewModel;

    public FanControlView(FanControlViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        _ = new SensorPoller(this, viewModel.RefreshAsync);
        SizeChanged += (_, _) => Drawer.Width = Math.Max(320, Math.Min(560, ActualWidth - 56));
    }

    /// <summary>Pulsar fuera del panel lateral lo cierra.</summary>
    private void Scrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _viewModel.CloseDrawerCommand.Execute(null);
}
