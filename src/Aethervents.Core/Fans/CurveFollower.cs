using Aethervents.Core.Sensors;

namespace Aethervents.Core.Fans;

/// <summary>Las temperaturas de una lectura que pueden seguir las curvas.</summary>
public sealed class FanTemperatures(float? cpu, float? gpu, float? disk, SensorSnapshot snapshot)
{
    public static FanTemperatures None { get; } = new(null, null, null, SensorSnapshot.Empty);

    public float? Cpu { get; } = cpu;
    public float? Gpu { get; } = gpu;

    /// <summary>El disco más caliente.</summary>
    public float? Disk { get; } = disk;

    public static FanTemperatures From(SensorSnapshot snapshot)
    {
        var summary = SensorSummary.From(snapshot);
        return new(summary.Cpu?.Temperature?.Value, summary.Gpu?.Temperature?.Value,
            summary.Drives.Max(d => d.Temperature?.Value), snapshot);
    }

    /// <param name="fallback">La fuente elegida no da lectura y se usa la más alta entre CPU y GPU.</param>
    public float? For(FanCurveDef curve, bool isGpuFan, out bool fallback)
    {
        fallback = false;
        float? own;
        switch (curve.Source)
        {
            case FanTempSource.Disk:
                own = Disk;
                break;
            case FanTempSource.Sensor:
                own = snapshot.Sensors.FirstOrDefault(s => s.Kind == SensorKind.Temperature && s.Id == curve.SensorId)?.Value;
                break;
            default:
                return FanCurves.Temperature(curve.Source, isGpuFan, Cpu, Gpu);
        }
        if (own is not null)
            return own;
        fallback = true;
        return FanCurves.SourceTemperature(Cpu, Gpu);
    }
}

/// <summary>
/// Temperatura que sigue una curva con su respuesta (B3): al subir espera a que el calor dure, y al bajar espera a que
/// se enfríe unos grados. De serie sigue la temperatura al momento.
/// </summary>
public sealed class CurveResponse
{
    /// <summary>A partir de aquí no se espera nunca para subir.</summary>
    public const float NoWaitTemp = 80f;

    private readonly Queue<(DateTimeOffset At, float Temp)> _recent = new();
    private float? _followed;
    private FanTempSource _source;
    private string? _sensorId;

    public float? Follow(DateTimeOffset now, float? temperature, FanCurveDef curve)
    {
        if (temperature is not { } temp || curve.Source != _source || curve.SensorId != _sensorId)
        {
            _recent.Clear();
            _followed = null;
            _source = curve.Source;
            _sensorId = curve.SensorId;
            if (temperature is null)
                return null;
            temp = temperature.Value;
        }

        // Se guarda también la última lectura anterior a la espera: así se sabe que el calor ha durado todo ese tiempo.
        var from = now - Delay(curve.Rise);
        _recent.Enqueue((now, temp));
        while (_recent.Count > 1 && _recent.ElementAt(1).At <= from)
            _recent.Dequeue();

        if (_followed is not { } followed)
            _followed = temp;
        else if (temp > followed)
            _followed = temp >= NoWaitTemp ? temp : Math.Max(followed, _recent.Min(r => r.Temp));
        else if (temp <= followed - curve.Margin)
            _followed = temp;
        return _followed;
    }

    private static TimeSpan Delay(FanRiseDelay rise) => rise switch
    {
        FanRiseDelay.Short => TimeSpan.FromSeconds(3),
        FanRiseDelay.Long => TimeSpan.FromSeconds(10),
        _ => TimeSpan.Zero,
    };
}

/// <summary>Velocidad que pide una curva (o una mezcla) para un canal. Cada canal tiene el suyo, porque guarda cómo va respondiendo.</summary>
public sealed class CurveFollower
{
    private readonly Dictionary<string, CurveResponse> _responses = new(StringComparer.Ordinal);

    /// <summary>La fuente que sigue no da lectura y se está usando otra.</summary>
    public string? Warning { get; private set; }

    public void Reset()
    {
        _responses.Clear();
        Warning = null;
    }

    public float? Duty(DateTimeOffset now, FanCurveDef curve, Func<string, FanCurveDef?> find, FanTemperatures temperatures, bool isGpuFan)
    {
        Warning = null;
        var parts = curve.IsMix ? curve.MixIds!.Select(find).OfType<FanCurveDef>().Where(c => !c.IsMix).ToArray() : [curve];
        foreach (var id in _responses.Keys.Where(id => parts.All(p => p.Id != id)).ToArray())
            _responses.Remove(id);

        float? duty = null;
        foreach (var part in parts)
        {
            float? temp = temperatures.For(part, isGpuFan, out bool fallback);
            if (fallback && temp is not null)
                Warning = $"No llega la temperatura que sigue «{part.Name}»: mientras tanto usa la más alta entre CPU y GPU.";
            if (!_responses.TryGetValue(part.Id, out var response))
                _responses[part.Id] = response = new CurveResponse();
            if (FanCurves.DutyFor(part.Points, response.Follow(now, temp, part)) is { } value)
                duty = duty is { } max ? Math.Max(max, value) : value;
        }
        return duty;
    }
}
