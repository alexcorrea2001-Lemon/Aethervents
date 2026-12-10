namespace Aethervents.Core.Fans;

public enum FanAction
{
    None,
    /// <summary>Escribir <see cref="FanDecision.Duty"/> en el chip.</summary>
    SetSoftware,
    /// <summary>Devolver el canal a la BIOS.</summary>
    SetDefault,
}

public readonly record struct FanDecision(FanAction Action, float Duty = 0)
{
    public static FanDecision None => new(FanAction.None);
    public static FanDecision Default => new(FanAction.SetDefault);
    public static FanDecision Set(float duty) => new(FanAction.SetSoftware, duty);
}

/// <summary>
/// Decide qué hacer con un canal en cada ciclo. Lógica pura, sin hardware, para poder probarla.
/// Reglas de seguridad, de más a menos prioritaria:
/// <list type="number">
/// <item>Bomba (más de 2500 RPM, o al 100 % sin RPM en la BIOS, o ya conocida): bloqueada para siempre, vuelve a la BIOS.</item>
/// <item>«Identificar»: 100 % durante 10 s y después vuelve a lo que tenía.</item>
/// <item>Sin lectura de RPM o sin temperatura de CPU: los canales en manual vuelven a la BIOS.</item>
/// <item>Ventilador parado en manual durante 6 s: vuelve a la BIOS.</item>
/// <item>Temperatura alta: los canales en manual suben al 100 %.</item>
/// </list>
/// Un canal que nunca se ha tocado no recibe ninguna orden.
/// </summary>
public sealed class FanChannelLogic
{
    private DateTimeOffset? _identifyUntil;
    private DateTimeOffset? _zeroSince;
    private bool _hadRpm;
    private bool _applied;
    private float? _lastTarget;

    public FanChannelLogic(string controlId, bool knownPump = false)
    {
        ControlId = controlId;
        if (knownPump)
            LockReason = "Bomba de refrigeración líquida: solo se vigila, nunca se controla.";
    }

    public string ControlId { get; }
    public FanMode Mode { get; private set; } = FanMode.Bios;
    public float ManualDuty { get; private set; } = 60f;
    public string? LockReason { get; private set; }
    public string? Warning { get; private set; }
    public bool IsLocked => LockReason is not null;

    /// <summary>Se ha detectado ahora como bomba: el servicio debe recordarlo.</summary>
    public bool PumpJustDetected { get; private set; }

    public int? IdentifySecondsLeft(DateTimeOffset now) =>
        _identifyUntil is { } until && until > now ? (int)Math.Ceiling((until - now).TotalSeconds) : null;

    /// <returns>Mensaje de error, o null si se aceptó.</returns>
    public string? TrySetManual(float duty)
    {
        if (IsLocked)
            return LockReason;
        Mode = FanMode.Manual;
        ManualDuty = FanLimits.ClampDuty(duty);
        Warning = null;
        _zeroSince = null;
        return null;
    }

    public void SetBios()
    {
        Mode = FanMode.Bios;
        Warning = null;
        _zeroSince = null;
    }

    public string? TryIdentify(DateTimeOffset now)
    {
        if (IsLocked)
            return LockReason;
        _identifyUntil = now.AddSeconds(FanLimits.IdentifySeconds);
        return null;
    }

    /// <param name="rpm">RPM del ventilador emparejado (null si no tiene sensor).</param>
    /// <param name="duty">Porcentaje que marca ahora el chip.</param>
    /// <param name="thermalOverride">Temperatura alta: los manuales al 100 %.</param>
    /// <param name="sensorsLost">Sin temperatura de CPU desde hace un rato.</param>
    public FanDecision Evaluate(DateTimeOffset now, float? rpm, float? duty, bool thermalOverride, bool sensorsLost)
    {
        PumpJustDetected = false;
        if (rpm > 0)
            _hadRpm = true;

        // 1. Bomba.
        if (!IsLocked)
        {
            bool fast = rpm > FanLimits.PumpRpm;
            bool fullWithoutTach = !_applied && Mode == FanMode.Bios && _identifyUntil is null
                                   && duty >= 99f && (rpm is null || rpm < 1f);
            if (fast || fullWithoutTach)
            {
                LockReason = fast
                    ? $"Gira a {rpm:0} RPM: es una bomba de refrigeración líquida. Solo se vigila, nunca se controla."
                    : "Está al 100 % sin lectura de RPM: podría ser una bomba sin sensor. Solo se vigila, nunca se controla.";
                PumpJustDetected = true;
            }
        }
        if (IsLocked)
        {
            Mode = FanMode.Bios;
            _identifyUntil = null;
            return Release();
        }

        // 2. Identificar.
        if (_identifyUntil is { } until)
        {
            if (now < until)
                return Apply(FanLimits.MaxDuty, duty);
            _identifyUntil = null;
            if (Mode == FanMode.Bios)
                return Release();
        }

        if (Mode == FanMode.Manual)
        {
            // 3. Sin RPM no se puede vigilar el canal.
            if (rpm is null)
                return BackToBios("Sin lectura de RPM: ha vuelto a la BIOS por seguridad.");

            // Sin temperatura.
            if (sensorsLost)
                return BackToBios("Sin lectura de temperatura de la CPU: ha vuelto a la BIOS por seguridad.");

            // 4. Parado.
            if (rpm is 0f && _hadRpm)
            {
                _zeroSince ??= now;
                if (now - _zeroSince.Value >= TimeSpan.FromSeconds(FanLimits.StallSeconds))
                    return BackToBios($"Se paró al {ManualDuty:0} %: ha vuelto a la BIOS. Prueba un porcentaje más alto.");
            }
            else
            {
                _zeroSince = null;
            }

            // 5. Temperatura alta.
            return Apply(thermalOverride ? FanLimits.MaxDuty : ManualDuty, duty);
        }

        return Release();
    }

    /// <summary>Al parar el servicio: devolver a la BIOS lo que se haya tocado.</summary>
    public FanDecision Shutdown()
    {
        Mode = FanMode.Bios;
        _identifyUntil = null;
        return Release();
    }

    private FanDecision BackToBios(string warning)
    {
        Mode = FanMode.Bios;
        Warning = warning;
        _zeroSince = null;
        return Release();
    }

    private FanDecision Apply(float target, float? duty)
    {
        // Se reescribe si cambia el objetivo o si el chip se ha desviado (la BIOS puede pisarlo).
        bool needed = !_applied || _lastTarget != target || duty is null || MathF.Abs(duty.Value - target) > 3f;
        _applied = true;
        _lastTarget = target;
        return needed ? FanDecision.Set(target) : FanDecision.None;
    }

    private FanDecision Release()
    {
        if (!_applied)
            return FanDecision.None;
        _applied = false;
        _lastTarget = null;
        return FanDecision.Default;
    }
}

/// <summary>
/// Vigila las temperaturas para el control de ventiladores: activa el modo «temperatura alta»
/// con histéresis y detecta cuándo se ha perdido la lectura de la CPU.
/// </summary>
public sealed class ThermalGuard
{
    private DateTimeOffset? _cpuMissingSince;

    public bool Override { get; private set; }
    public bool SensorsLost { get; private set; }

    public void Update(DateTimeOffset now, float? cpuTemp, float? gpuTemp)
    {
        if (cpuTemp is null)
        {
            _cpuMissingSince ??= now;
            SensorsLost = now - _cpuMissingSince.Value >= TimeSpan.FromSeconds(FanLimits.SensorLossSeconds);
        }
        else
        {
            _cpuMissingSince = null;
            SensorsLost = false;
        }

        bool hot = cpuTemp >= FanLimits.CpuHotOn || gpuTemp >= FanLimits.GpuHotOn;
        bool cool = (cpuTemp ?? 0) < FanLimits.CpuHotOff && (gpuTemp ?? 0) < FanLimits.GpuHotOff;
        if (hot)
            Override = true;
        else if (cool)
            Override = false;
    }
}
