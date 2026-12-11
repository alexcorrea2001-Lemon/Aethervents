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
    }

    private void Scrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _viewModel.CloseDrawerCommand.Execute(null);
}
