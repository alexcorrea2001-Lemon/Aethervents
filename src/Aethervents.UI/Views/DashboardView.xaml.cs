using System.Windows.Controls;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class DashboardView : UserControl
{
    public DashboardView(DashboardViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        _ = new SensorPoller(this, viewModel.RefreshAsync);
        SizeChanged += (_, _) => Adapt(viewModel);
    }

    /// <summary>Con poco ancho la columna de memoria, discos e iluminación pasa debajo, a todo el ancho.</summary>
    private void Adapt(DashboardViewModel viewModel)
    {
        bool narrow = ActualWidth < 880;
        viewModel.Compact = narrow;
        Grid.SetRow(SideStack, narrow ? 1 : 0);
        Grid.SetColumn(SideStack, narrow ? 0 : 2);
        Grid.SetColumnSpan(SideStack, narrow ? 3 : 1);
    }
}
