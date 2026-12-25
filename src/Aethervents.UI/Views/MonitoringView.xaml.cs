using System.Windows.Controls;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class MonitoringView : UserControl
{
    public MonitoringView(MonitoringViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        _ = new SensorPoller(this, viewModel.RefreshAsync);
        SizeChanged += (_, _) => viewModel.Compact = ActualWidth < 900;
    }
}
