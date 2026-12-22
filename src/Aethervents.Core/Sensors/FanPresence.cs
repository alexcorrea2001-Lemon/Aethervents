namespace Aethervents.Core.Sensors;

/// <summary>
/// Sabe qué ventiladores existen de verdad. El chip de la placa tiene más canales de control que
/// ventiladores conectados, y un canal vacío enseña lo que dejó la BIOS (un 30 % o un 100 % que no significa nada).
/// Un ventilador «existe» si no se ha visto aún o si ha girado alguna vez; si solo ha marcado 0 RPM, no hay nada conectado.
/// </summary>
public sealed class FanPresence
{
    private readonly Dictionary<string, bool> _spun = new(StringComparer.Ordinal);

    /// <param name="max">Máximo desde que arrancó el servicio: un ventilador que giró antes de abrir la app también existe.</param>
    public void Observe(string fanId, float? rpm, float? max = null)
    {
        if (rpm is not { } value)
            return;
        if (value > 0 || max > 0)
            _spun[fanId] = true;
        else if (!_spun.ContainsKey(fanId))
            _spun[fanId] = false;
    }

    public bool HasFan(string fanId) => !_spun.TryGetValue(fanId, out var spun) || spun;

    /// <summary>Si el control tiene un ventilador de pareja que existe. Sin pareja conocida, se deja como está.</summary>
    public bool ControlHasFan(string controlId) =>
        SensorPreferences.PairedFanId(controlId) is not { } fanId || HasFan(fanId);
}
