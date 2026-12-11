using System.Windows.Controls;
using System.Windows.Input;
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

    /// <summary>Pulsar la fila añade o quita el sensor de la gráfica. El lápiz y el editor no llegan aquí.</summary>
    private void Row_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.FrameworkElement { DataContext: SensorRowViewModel row })
            row.IsSelected = !row.IsSelected;
    }

    /// <summary>Elegir un componente en la lista del Detalle.</summary>
    private void Group_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.FrameworkElement { DataContext: HardwareGroupViewModel group } && DataContext is MonitoringViewModel vm)
            vm.SelectedGroup = group;
    }
}
