using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>Escribe el porcentaje en un canal.</summary>
public sealed class ControlWriter(IControl control, Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);

    public void Set(float duty) => control.SetSoftware(duty);
}
