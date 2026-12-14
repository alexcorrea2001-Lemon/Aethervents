using System.Windows.Controls;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        // Rendimiento se mide solo mientras Ajustes está a la vista.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is SettingsViewModel vm)
                _ = new SensorPoller(this, vm.Performance.RefreshAsync);
        };
    }
}
