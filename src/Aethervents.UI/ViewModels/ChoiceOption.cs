using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Opción de un grupo de botones segmentados (filtro o rango de tiempo).</summary>
public sealed class ChoiceOption<T>(string label, T value, Action<ChoiceOption<T>> onChecked) : ObservableObject
{
    private bool _isChecked;

    public string Label { get; } = label;
    public T Value { get; } = value;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (Set(ref _isChecked, value) && value)
                onChecked(this);
        }
    }
}
