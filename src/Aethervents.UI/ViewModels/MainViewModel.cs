using System.Windows.Controls;
using Aethervents.Core.Setup;
using Aethervents.UI.Services;
using Aethervents.UI.Views;

namespace Aethervents.UI.ViewModels;

/// <summary>Sección de la barra de navegación. La vista se crea al entrar, para no gastar memoria en las demás.</summary>
/// <param name="Scrolls">Si la sección se desplaza entera. Monitoring no: mantiene fija la gráfica y desplaza solo su lista.</param>
public sealed record NavItem(string Title, string Glyph, Func<object> CreateView, bool Scrolls = true)
{
    /// <summary>Lo que lee el Narrador.</summary>
    public override string ToString() => Title;
}

public sealed class MainViewModel : ObservableObject
{
    private NavItem? _selectedItem;
    private FirstRunViewModel? _firstRun;
    private object? _currentView;
    private ScrollBarVisibility _contentScroll = ScrollBarVisibility.Auto;

    /// <summary>La ventana principal abierta (para ir a una sección desde otra).</summary>
    public static MainViewModel? Current { get; private set; }

    /// <summary>Al cerrar la ventana: suelta la pantalla y para la guía, para que su memoria se libere en la bandeja.</summary>
    public static void OnWindowClosed()
    {
        Current?._firstRun?.Stop();
        Current = null;
    }

    public MainViewModel()
    {
        Current = this;
        NavItems =
        [
            new("Inicio", "", () => new DashboardView(new DashboardViewModel())),
            new("Ventiladores", "", () => new FanControlView(new FanControlViewModel()), Scrolls: false),
            new("Iluminación", "", () => new LightingView(new LightingViewModel()), Scrolls: false),
            new("Monitorización", "", () => new MonitoringView(new MonitoringViewModel())),
            new("Ajustes", "", () => new SettingsView { DataContext = new SettingsViewModel() }),
        ];
        SelectedItem = NavItems[0];
        if (FirstRunGuide.ShouldShow(App.UiSettings))
            ShowFirstRun();
    }

    /// <summary>La guía de primeros pasos abierta, o null.</summary>
    public FirstRunViewModel? FirstRun
    {
        get => _firstRun;
        private set
        {
            if (Set(ref _firstRun, value))
                OnPropertyChanged(nameof(IsFirstRunOpen));
        }
    }

    public bool IsFirstRunOpen => _firstRun is not null;

    /// <summary>Abre la guía de primeros pasos (la primera vez sola; después, desde Ajustes).</summary>
    public void ShowFirstRun()
    {
        if (_firstRun is not null)
            return;
        FirstRun = new FirstRunViewModel(() =>
        {
            FirstRun = null;
            // Lo elegido se ve al momento en el Inicio.
            if (SelectedItem is { } item)
                CurrentView = item.CreateView();
        });
    }

    public IReadOnlyList<NavItem> NavItems { get; }

    /// <summary>Vuelve a crear la pantalla abierta (tras recuperar una copia de los ajustes).</summary>
    public void ReloadSection()
    {
        if (SelectedItem is { } item)
            CurrentView = item.CreateView();
    }

    /// <summary>Va a la sección con ese título («Ventiladores», «Ajustes»…).</summary>
    public void OpenSection(string title)
    {
        var item = NavItems.FirstOrDefault(n => n.Title == title);
        if (item is not null && SelectedItem != item)
            SelectedItem = item;
    }

    /// <summary>Va a Iluminación; con <paramref name="deviceKey"/>, abre el panel de ese dispositivo.</summary>
    public void OpenLighting(string? deviceKey)
    {
        var item = NavItems.First(n => n.Title == "Iluminación");
        if (deviceKey is null)
        {
            if (SelectedItem != item)
                SelectedItem = item;
            return;
        }
        // Se crea la vista con el dispositivo a abrir, aunque ya estuviera en Iluminación.
        if (Set(ref _selectedItem, item, nameof(SelectedItem)))
            ContentScroll = item.Scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        CurrentView = new LightingView(new LightingViewModel(deviceKey));
    }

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
