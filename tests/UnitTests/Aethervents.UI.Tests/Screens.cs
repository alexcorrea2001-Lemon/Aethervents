using System.Windows;
using Aethervents.Core.Lighting;
using Aethervents.Core.Settings;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;
using Aethervents.UI.Views;
using static Aethervents.UI.Tests.WpfHost;

namespace Aethervents.UI.Tests;

/// <summary>Recorre todas las pantallas de la ventana de verdad, con datos, para comprobarlas una a una.</summary>
internal static class Screens
{
    public static void Visit(double width, double height, AppTheme theme, Action<MainWindow, string> check)
    {
        using var service = new FakeService();
        var before = App.UiSettings;
        App.UiSettings = new UiSettings { Theme = theme, FirstRunDone = true };
        ThemeManager.Apply(App.UiSettings);
        MainWindow? window = null;
        try
        {
            window = new MainWindow
            {
                Width = width, Height = height, Left = -5000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
            };
            window.Show();
            var main = (MainViewModel)window.DataContext;
            void Check(string name) { Settle(); check(window, name); }
            T Go<T>(string title) where T : class
            {
                main.OpenSection(title);
                Settle();
                return (T)((FrameworkElement)main.CurrentView!).DataContext;
            }

            Check("inicio");
            var home = Go<DashboardViewModel>("Inicio");
            home.IsCustomizing = true;
            Check("inicio-personalizar");
            home.IsCustomizing = false;

            var fans = Go<FanControlViewModel>("Ventiladores");
            Check("ventiladores");
            foreach (var group in fans.VisibleGroups.ToArray())
            {
                group.ToggleEditCommand.Execute(null);
                Check("ventiladores-editar-" + group.ControlId);
                group.ToggleEditCommand.Execute(null);
            }
            fans.ShowCurves = true;
            Check("curvas");
            fans.UserOptions.Single(o => o.Value == "u-baja").IsChecked = true;
            fans.ShowAdvanced = true;
            Check("curva-propia");
            fans.UserOptions.Single(o => o.Value == "u-mezcla").IsChecked = true;
            Check("mezcla");

            Go<LightingViewModel>("Iluminación");
            Check("iluminacion");
            foreach (var mode in new[] { LightingMode.Temperature, LightingMode.Breathing, LightingMode.Hardware, LightingMode.PerLed })
            {
                service.BoardEffect = new LightingEffect { Mode = mode };
                main.OpenLighting("placa");
                Check("dispositivo-" + mode);
            }

            var sensors = Go<MonitoringViewModel>("Monitorización");
            Check("monitorizacion");
            sensors.ShowSummary = false;
            var board = sensors.Groups.First(g => g.Rows.Any(r => r.Id == "f1"));
            sensors.SelectedGroup = board;
            board.Rows.First(r => r.Id == "f1").ToggleEditCommand.Execute(null);
            Check("monitorizacion-detalle");

            var settings = Go<SettingsViewModel>("Ajustes");
            foreach (var section in settings.Sections)
            {
                section.IsChecked = true;
                Check("ajustes-" + settings.Sections.ToList().IndexOf(section));
            }

            main.OpenSection("Inicio");
            main.ShowFirstRun();
            for (int step = 0; step <= FirstRunViewModel.StepDone; step++)
            {
                main.FirstRun!.Step = step;
                Check("guia-" + step);
            }
        }
        finally
        {
            window?.Close();
            MainViewModel.OnWindowClosed();
            App.UiSettings = before;
            ThemeManager.Apply(before);
            Pump();
        }
    }

    /// <summary>Espera a que lleguen los datos (algunas peticiones pasan por otro hilo).</summary>
    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Pump();
            Thread.Sleep(15);
        }
        Pump();
    }
}
