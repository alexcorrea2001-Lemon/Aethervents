namespace Aethervents.Core.Alerts;

/// <summary>Un ventilador tal como lo ve el vigilante de avisos.</summary>
public sealed record FanAlertInput(string Id, string Name, float? Rpm, float? Duty, bool EverSpun, bool IsPump);

/// <summary>Una lectura para los avisos: si el servicio responde, temperaturas y ventiladores.</summary>
public sealed record AlertInput(bool ServiceUp, float? CpuTemp, float? GpuTemp, IReadOnlyList<FanAlertInput> Fans);

/// <summary>Aviso para mostrar en Windows.</summary>
public sealed record Alert(string Key, string Title, string Message);

/// <summary>
/// Decide qué avisos mostrar a partir de lecturas periódicas. Cada aviso sale una vez al empezar el problema y,
/// si sigue, se repite cada <see cref="Repeat"/>. Las temperaturas se rearman al bajar <see cref="Hysteresis"/> grados;
/// los ventiladores necesitan dos lecturas seguidas, para no avisar de un tirón puntual.
/// </summary>
public sealed class AlertEngine
{
    public const float CpuHot = 90f;
    public const float GpuHot = 85f;
    public const float Hysteresis = 5f;
    /// <summary>Porcentaje a partir del cual un ventilador debería girar (por debajo, algunos se paran a propósito).</summary>
    public const float FanStopDuty = 40f;
    public const float PumpLowRpm = 500f;
    public static readonly TimeSpan Repeat = TimeSpan.FromMinutes(10);

    private sealed class Tracker
    {
        public bool Active;
        public int Streak;
        public DateTimeOffset FiredAt;
    }

    private readonly Dictionary<string, Tracker> _trackers = new(StringComparer.Ordinal);
    private bool _serviceSeen;
    private bool _serviceAlerted;

    public IReadOnlyList<Alert> Check(AlertInput input, DateTimeOffset now, AlertSettings? settings = null)
    {
        var s = settings ?? new AlertSettings();
        var alerts = new List<Alert>();

        if (!input.ServiceUp)
        {
            if (_serviceSeen && !_serviceAlerted && s.ServiceDown)
            {
                _serviceAlerted = true;
                alerts.Add(new Alert("service", "Servicio de Aethervents detenido",
                    "Los ventiladores han vuelto a la BIOS y no hay datos. Abre Aethervents y pulsa «Iniciar servicio»."));
            }
            return alerts;
        }
        _serviceSeen = true;
        _serviceAlerted = false;

        if (input.CpuTemp is { } cpu && Step("cpu", cpu >= s.CpuHot, cpu < s.CpuHot - Hysteresis, 1, now))
            alerts.Add(new Alert("cpu", "Procesador muy caliente",
                $"El procesador está a {cpu:0} °C. Comprueba que los ventiladores y la bomba funcionan."));

        if (input.GpuTemp is { } gpu && Step("gpu", gpu >= s.GpuHot, gpu < s.GpuHot - Hysteresis, 1, now))
            alerts.Add(new Alert("gpu", "Tarjeta gráfica muy caliente",
                $"La tarjeta gráfica está a {gpu:0} °C. Comprueba sus ventiladores y que la caja respire."));

        foreach (var fan in input.Fans)
        {
            if (fan.Rpm is not { } rpm || !fan.EverSpun)
                continue;
            if (fan.IsPump)
            {
                if (Step("pump:" + fan.Id, rpm < s.PumpLowRpm, rpm >= s.PumpLowRpm, 2, now))
                    alerts.Add(new Alert("pump:" + fan.Id, "Bomba de la refrigeración líquida lenta",
                        $"«{fan.Name}» va a {rpm:0} RPM. Si la bomba se para, el procesador se calienta en minutos: revisa la refrigeración."));
            }
            else
            {
                bool stopped = s.FanStopped && rpm < 1f && fan.Duty >= FanStopDuty;
                if (Step("fan:" + fan.Id, stopped, !stopped, 2, now))
                    alerts.Add(new Alert("fan:" + fan.Id, "Ventilador parado",
                        $"«{fan.Name}» no gira aunque recibe el {fan.Duty:0} %. ¿Se ha desenchufado o atascado?"));
            }
        }
        return alerts;
    }

    /// <summary>Avanza el estado de un aviso; true si hay que mostrarlo ahora.</summary>
    private bool Step(string key, bool on, bool off, int needed, DateTimeOffset now)
    {
        if (!_trackers.TryGetValue(key, out var t))
            _trackers[key] = t = new Tracker();
        if (off)
        {
            t.Active = false;
            t.Streak = 0;
            return false;
        }
        if (!on)
            return false;
        t.Streak++;
        if (!t.Active)
        {
            if (t.Streak < needed)
                return false;
            t.Active = true;
            t.FiredAt = now;
            return true;
        }
        if (now - t.FiredAt < Repeat)
            return false;
        t.FiredAt = now;
        return true;
    }
}
