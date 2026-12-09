using System.Windows;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this, App.UiSettings.Theme);
    }
}
