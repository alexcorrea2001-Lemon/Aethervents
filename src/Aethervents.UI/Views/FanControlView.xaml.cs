using System.Windows.Controls;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class FanControlView : UserControl
{
    public FanControlView(FanControlViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        _ = new SensorPoller(this, viewModel.RefreshAsync);
    }
}
