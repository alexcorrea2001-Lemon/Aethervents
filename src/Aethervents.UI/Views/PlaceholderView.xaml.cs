using System.Windows.Controls;

namespace Aethervents.UI.Views;

/// <summary>Sección todavía no construida: dice qué contendrá y en qué fase llega.</summary>
public partial class PlaceholderView : UserControl
{
    public PlaceholderView(string title, string description, string phase)
    {
        InitializeComponent();
        TitleText.Text = title;
        DescriptionText.Text = description;
        PhaseText.Text = $"Disponible a partir de la {phase}.";
    }
}
