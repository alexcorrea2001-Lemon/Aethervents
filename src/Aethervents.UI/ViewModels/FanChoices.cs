using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

/// <summary>Opción de «Unir con…»: el canal que mandará en el grupo.</summary>
public sealed record JoinOption(string LeaderId, string Label);

/// <summary>
/// Qué sigue un ventilador, en su desplegable: el modo general, una curva concreta, un porcentaje fijo o la BIOS.
/// </summary>
/// <param name="IsHeader">Título de apartado («De serie», «Tus curvas»…): no se puede elegir.</param>
/// <param name="Indented">Opción dentro de un apartado (se dibuja con sangría).</param>
public sealed record FollowOption(FanMode Mode, string? CurveId, string Label, bool IsHeader = false, bool Indented = false)
{
    public override string ToString() => Label;

    public static FollowOption Header(string title) => new(FanMode.Bios, null, title, IsHeader: true);
}

/// <summary>
/// Ficha del modo general: nombre, texto corto y miniatura de la curva. Sin puntos es la BIOS.
/// </summary>
public sealed class CurveChoice(string label, string? value, string subtitle, FanCurvePoint[]? points,
    Action<CurveChoice> onChecked) : ObservableObject
{
    private bool _isChecked;

    public string Label { get; } = label;
    public string? Value { get; } = value;
    public string Subtitle { get; } = subtitle;
    public FanCurvePoint[]? Points { get; } = points;

    /// <summary>Icono de la opción en el Inicio.</summary>
    public string Icon => Value switch
    {
        null => "\uE964",
        "silent" => "\uE708",
        "balanced" => "\uE9E9",
        "performance" => "\uE7FC",
        "max" => "\uE945",
        _ => "\uE9D9",
    };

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

/// <summary>Línea del desplegable del modo general: un apartado (sin curva) o una opción.</summary>
public sealed record ActiveMenuItem(string Label, string? Subtitle, IReadOnlyList<FanCurvePoint>? Points, CurveChoice? Choice)
{
    public override string ToString() => Label;
    public bool IsHeader => Choice is null;
    public bool HasCurve => Points is { Count: > 0 };
    public bool Indented => Choice is not null;
}

/// <summary>Un ventilador unido a otro, con su botón para separarlo.</summary>
public sealed record GroupMemberItem(string ControlId, string Name, RelayCommand SeparateCommand);
