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
    }

    /// <summary>Pulsar fuera del panel lateral lo cierra.</summary>
    private void Scrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _viewModel.CloseDrawerCommand.Execute(null);
}
