using Aethervents.UI.Services;
using Aethervents.UI.Views;

namespace Aethervents.UI.ViewModels;

/// <summary>Sección de la barra de navegación. La vista se crea al entrar, para no gastar memoria en las demás.</summary>
public sealed record NavItem(string Title, string Glyph, Func<object> CreateView);

public sealed class MainViewModel : ObservableObject
{
    private NavItem? _selectedItem;
    private object? _currentView;

    public MainViewModel()
    {
        NavItems =
        [
            new("Dashboard", "", () => new PlaceholderView("Dashboard",
                "Vista general del equipo: temperaturas, carga, ventiladores y alertas.", "Fase 2")),
            new("Fan Control", "", () => new PlaceholderView("Fan Control",
                "Control manual y curvas de los ventiladores, con protección de la bomba.", "Fase 3")),
            new("RGB Control", "", () => new PlaceholderView("RGB Control",
                "Colores, efectos e iluminación según la temperatura.", "Fase 4")),
            new("Monitoring", "", () => new PlaceholderView("Monitoring",
                "Gráficas en tiempo real, historial, alertas y exportación CSV.", "Fase 2")),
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
                CurrentView = value.CreateView();
        }
    }

    public object? CurrentView
    {
        get => _currentView;
        private set => Set(ref _currentView, value);
    }
}
