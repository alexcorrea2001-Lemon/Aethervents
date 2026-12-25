using Aethervents.Core.Fans;
using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service;

/// <summary>
/// Lo que <see cref="FanController"/> necesita de un canal de ventilador (B1). En el servicio lo da LibreHardwareMonitor
/// (<see cref="LhmFanPort"/>); en las pruebas, un chip falso. Los valores son los del chip, sin limpiar.
/// </summary>
public interface IFanPort
{
    /// <summary>Identificador del sensor de control, por ejemplo «/lpc/nct6798d/control/1».</summary>
    string ControlId { get; }
    string Name { get; }
    string ChipId { get; }
    /// <summary>Tipo de chip de LibreHardwareMonitor («SuperIO», «GpuNvidia»…), para <see cref="FanChips"/>.</summary>
    string ChipType { get; }
    /// <summary>Porcentaje que marca ahora el chip.</summary>
    float? Duty { get; }
    /// <summary>Sensor de RPM emparejado, o null si todavía no aparece.</summary>
    string? FanId { get; }
    string? FanName { get; }
    float? Rpm { get; }
    void SetSoftware(float duty);
    void SetDefault();
}

/// <summary>Un canal de LibreHardwareMonitor. El sensor de RPM aparece tras la primera lectura: se busca cada vez hasta encontrarlo.</summary>
public sealed class LhmFanPort(IHardware chip, ISensor control) : IFanPort
{
    private readonly ControlWriter _writer = new(control.Control);
    private ISensor? _fan;

    public string ControlId { get; } = control.Identifier.ToString();
    public string Name => control.Name;
    public string ChipId { get; } = chip.Identifier.ToString();
    public string ChipType { get; } = chip.HardwareType.ToString();
    public float? Duty => control.Value;
    public string? FanId => Fan?.Identifier.ToString();
    public string? FanName => Fan?.Name;
    public float? Rpm => Fan?.Value;

    private ISensor? Fan =>
        _fan ??= chip.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Fan && s.Index == control.Index);

    public void SetSoftware(float duty) => _writer.Set(duty);
    public void SetDefault() => control.Control.SetDefault();

    /// <summary>Canales controlables: placa (chip Super I/O de cualquier marca), líquidas por USB y gráficas NVIDIA y AMD.</summary>
    public static IEnumerable<IFanPort> From(Computer computer) =>
        computer.Hardware.SelectMany(h => h.SubHardware.Prepend(h))
            .Where(h => FanChips.IsControllable(h.HardwareType.ToString()))
            .OrderBy(h => FanChips.Order(h.HardwareType.ToString()))
            .SelectMany(chip => chip.Sensors
                .Where(s => s.SensorType == SensorType.Control && s.Control is not null)
                .Select(s => (IFanPort)new LhmFanPort(chip, s)));
}
