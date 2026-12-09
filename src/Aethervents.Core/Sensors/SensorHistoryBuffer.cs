namespace Aethervents.Core.Sensors;

/// <summary>
/// Historial reciente en memoria (10 minutos por defecto) para las gráficas.
/// Un búfer circular de float por sensor: unos 250 KB con 200 sensores a 2 s.
/// No es seguro entre hilos: quien lo use debe protegerlo.
/// </summary>
public sealed class SensorHistoryBuffer
{
    public const int MaxSensorsPerRequest = 8;
    public const int MinSeconds = 10;

    private readonly TimeSpan _window;
    private readonly Dictionary<string, float[]> _series = new(StringComparer.Ordinal);
    private int _intervalMs;
    private int _capacity;
    private int _head;   // posición donde se escribirá el siguiente punto
    private int _count;  // puntos válidos en el búfer
    private DateTimeOffset _lastUtc = DateTimeOffset.MinValue;

    public SensorHistoryBuffer(TimeSpan window) => _window = window;

    public int WindowSeconds => (int)_window.TotalSeconds;

    public int Count => _count;

    public void Add(SensorSnapshot snapshot)
    {
        if (snapshot.IntervalMs != _intervalMs)
            Reset(snapshot.IntervalMs);

        foreach (var reading in snapshot.Sensors)
        {
            if (!_series.TryGetValue(reading.Id, out var ring))
            {
                ring = new float[_capacity];
                Array.Fill(ring, float.NaN);
                _series[reading.Id] = ring;
            }
            ring[_head] = reading.Value ?? float.NaN;
        }

        // Los sensores que no vinieron en esta lectura dejan un hueco.
        if (_series.Count > snapshot.Sensors.Length)
        {
            var present = new HashSet<string>(snapshot.Sensors.Select(s => s.Id), StringComparer.Ordinal);
            foreach (var (id, ring) in _series)
                if (!present.Contains(id))
                    ring[_head] = float.NaN;
        }

        _head = (_head + 1) % _capacity;
        _count = Math.Min(_count + 1, _capacity);
        _lastUtc = snapshot.TakenAtUtc;
    }

    public SensorHistory Get(SensorHistoryRequest request)
    {
        int seconds = Math.Clamp(request.Seconds, MinSeconds, WindowSeconds);
        int wanted = _intervalMs == 0 ? 0 : Math.Min(_count, Math.Max(1, seconds * 1000 / _intervalMs));

        var series = request.SensorIds
            .Distinct(StringComparer.Ordinal)
            .Take(MaxSensorsPerRequest)
            .Select(id => new SensorSeries(id, Read(id, wanted)))
            .ToArray();

        return new SensorHistory(_lastUtc, _intervalMs, series);
    }

    private float?[] Read(string id, int wanted)
    {
        var result = new float?[wanted];
        if (!_series.TryGetValue(id, out var ring))
            return result;

        int start = (_head - wanted + _capacity) % _capacity;
        for (int i = 0; i < wanted; i++)
        {
            float v = ring[(start + i) % _capacity];
            result[i] = float.IsNaN(v) ? null : v;
        }
        return result;
    }

    private void Reset(int intervalMs)
    {
        _intervalMs = Math.Max(100, intervalMs);
        _capacity = Math.Max(2, (int)(_window.TotalMilliseconds / _intervalMs));
        _series.Clear();
        _head = 0;
        _count = 0;
    }
}
