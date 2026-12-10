using System.Windows.Controls;
using Aethervents.UI.Services;
using Aethervents.UI.Views;

namespace Aethervents.UI.ViewModels;

/// <summary>Sección de la barra de navegación. La vista se crea al entrar, para no gastar memoria en las demás.</summary>
/// <param name="Scrolls">Si la sección se desplaza entera. Monitoring no: mantiene fija la gráfica y desplaza solo su lista.</param>
public sealed record NavItem(string Title, string Glyph, Func<object> CreateView, bool Scrolls = true);

public sealed class MainViewModel : ObservableObject
{
    private NavItem? _selectedItem;
    private object? _currentView;
    private ScrollBarVisibility _contentScroll = ScrollBarVisibility.Auto;

    public MainViewModel()
    {
        NavItems =
        [
            new("Dashboard", "", () => new DashboardView(new DashboardViewModel())),
            new("Fan Control", "", () => new PlaceholderView("Fan Control",
                "Control manual y curvas de los ventiladores, con protección de la bomba.", "Fase 3")),
            new("RGB Control", "", () => new PlaceholderView("RGB Control",
                "Colores, efectos e iluminación según la temperatura.", "Fase 4")),
            new("Monitoring", "", () => new MonitoringView(new MonitoringViewModel()), Scrolls: false),
            new("Profiles", "", () => new PlaceholderView("Profiles",
                "Perfiles de refrigeración e iluminación, y cambio automático.", "Fase 5")),
            new("Settings", "", () => new SettingsView { DataContext = new SettingsViewModel() }),
        ];
        SelectedItem = NavItems[0];
    }

    public IReadOnlyList<NavItem> NavItems { get; }

    public ServiceConnection Connection => App.Connection;

    public NavItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (Set(ref _selectedItem, value) && value is not null)
            {
                ContentScroll = value.Scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                CurrentView = value.CreateView();
            }
        }
    }

    /// <summary>Barra de desplazamiento de toda la sección. Desactivada si la vista gestiona la suya.</summary>
    public ScrollBarVisibility ContentScroll
    {
        get => _contentScroll;
        private set => Set(ref _contentScroll, value);
    }

    public object? CurrentView
    {
        get => _currentView;
        private set => Set(ref _currentView, value);
    }
}
