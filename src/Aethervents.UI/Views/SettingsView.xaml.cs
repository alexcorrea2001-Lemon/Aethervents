using System.Windows;
using System.Windows.Controls;
using Aethervents.UI.Services;
using Aethervents.UI.ViewModels;

namespace Aethervents.UI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        // El tema y el color se ven al momento, pero sin «Guardar» se vuelve a lo guardado al salir.
        Unloaded += (_, _) => ThemeManager.Apply(App.UiSettings);
        // Rendimiento se mide solo mientras Ajustes está a la vista.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is SettingsViewModel vm)
                _ = new SensorPoller(this, vm.Performance.RefreshAsync);
        };
        SizeChanged += (_, _) => Adapt();
    }

    /// <summary>Con poco ancho los bloques pasan arriba, en fila: al lado no cabían los botones y se quedaban cortados.</summary>
    private void Adapt()
    {
        bool narrow = ActualWidth < 760;
        SectionsColumn.Width = new GridLength(narrow ? 0 : 220);
        SectionList.ItemsPanel = (ItemsPanelTemplate)FindResource(narrow ? "Sections.Row" : "Sections.Column");
        Grid.SetColumnSpan(SectionList, narrow ? 2 : 1);
        SectionList.Margin = narrow ? new Thickness(0, 0, 0, 14) : new Thickness(0, 0, 24, 0);
        Grid.SetRow(SectionContent, narrow ? 1 : 0);
        Grid.SetColumn(SectionContent, narrow ? 0 : 1);
        Grid.SetColumnSpan(SectionContent, narrow ? 2 : 1);
    }
}
