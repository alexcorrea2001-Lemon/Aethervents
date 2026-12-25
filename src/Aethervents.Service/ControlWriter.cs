using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>
/// Escribe el porcentaje en un canal. LibreHardwareMonitor solo escribe en el chip si el valor cambia, y si el chip está
/// ocupado pierde la orden sin avisar (H13): pedirle otra vez lo mismo no hace nada. Aquí se le obliga a escribirlo de verdad.
/// </summary>
public sealed class ControlWriter(IControl control, Func<DateTimeOffset>? clock = null)
{
    /// <summary>Espera entre repeticiones: hay chips que nunca llegan al valor pedido y no hay que escribirles cada segundo.</summary>
    public static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(5);

    private const float Nudge = 0.1f;

    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private DateTimeOffset? _lastWrite;

    public void Set(float duty)
    {
        var now = _now();
        bool same = control.ControlMode == ControlMode.Software && control.SoftwareValue == duty;
        if (same)
        {
            if (_lastWrite is { } last && now - last < RetryEvery && now >= last)
                return;
            // Un valor casi igual, para que el siguiente cuente como un cambio.
            control.SetSoftware(duty >= 1f ? duty - Nudge : duty + Nudge);
        }
        _lastWrite = now;
        control.SetSoftware(duty);
    }
}
