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
/// <item>Bomba (más de 2500 RPM, o al 100 % sin RPM con la BIOS al mando, o ya conocida): bloqueada para siempre, vuelve a la BIOS.</item>
/// <item>«Identificar»: 100 % durante 10 s y después vuelve a lo que tenía.</item>
/// <item>Sin lectura de RPM o sin temperatura de CPU: el canal vuelve a la BIOS.</item>
/// <item>Ventilador parado durante 6 s estando controlado: vuelve a la BIOS.</item>
/// <item>Temperatura alta: los canales controlados suben al 100 %.</item>
/// </list>
/// En Auto el canal sigue la curva del modo general: sube en el acto y baja como mucho
/// <see cref="FallPerTick"/> puntos por ciclo, para que el ruido no suba y baje a cada momento.
/// Un canal que nunca se ha tocado no recibe ninguna orden.
/// </summary>
public sealed class FanChannelLogic
{
    /// <summary>Puntos que puede bajar un canal en Auto en cada ciclo.</summary>
    public const float FallPerTick = 3f;

    private DateTimeOffset? _identifyUntil;
    private DateTimeOffset? _zeroSince;
    private bool _hadRpm;
    private bool _userSaysNotPump;
    private bool _applied;
    private float? _lastTarget;
    private float? _smoothed;

    /// <param name="canBePump">
    /// False en los ventiladores de la gráfica: pueden pasar de 2500 RPM al máximo y nunca son una bomba.
    /// </param>
    /// <param name="notPump">
    /// El usuario confirmó que no es una bomba: no se bloquea por estar al 100 % sin RPM. Si gira como una bomba
    /// (más de 2500 RPM) se bloquea igualmente.
    /// </param>
    public FanChannelLogic(string controlId, bool knownPump = false, bool canBePump = true, bool notPump = false)
    {
        ControlId = controlId;
        CanBePump = canBePump;
        _userSaysNotPump = notPump;
        if (knownPump && !notPump)
        {
            LockReason = PumpReason;
            Mode = FanMode.Bios;
        }
    }

    private const string PumpReason = "Bomba de refrigeración líquida: solo se vigila, nunca se controla.";

    /// <summary>La BIOS deja al 100 % las salidas de bomba, estén o no conectadas: sin RPM no se sabe cuál de las dos es.</summary>
    private const string NoTachReason =
        "Está al 100 % sin lectura de RPM: no hay nada conectado o es una bomba sin sensor. Solo se vigila, nunca se controla.";

    public string ControlId { get; }
    public bool CanBePump { get; }
    public FanMode Mode { get; private set; } = FanMode.Auto;

    /// <summary>Curva elegida para este canal (modo <see cref="FanMode.Curve"/>).</summary>
    public string? CurveId { get; private set; }

    /// <summary>Sigue una curva: la del modo general (Auto) o una concreta (Curve).</summary>
    public bool FollowsCurve => Mode is FanMode.Auto or FanMode.Curve;
    public float ManualDuty { get; private set; } = 60f;
    public string? LockReason { get; private set; }

    /// <summary>El usuario dijo que no es una bomba (se guarda para el siguiente arranque).</summary>
    public bool UserSaysNotPump => _userSaysNotPump;

    /// <summary>
    /// «No es una bomba»: quita el bloqueo cuando el usuario lo confirma. Devuelve el motivo si no se puede
    /// (gira como una bomba ahora mismo) o null si se ha desbloqueado. El canal vuelve a la BIOS.
    /// </summary>
    public string? UnlockPump(float? rpm)
    {
        if (!CanBePump)
            return "Los ventiladores de la gráfica no se bloquean como bomba.";
        if (rpm > FanLimits.PumpRpm)
            return $"Gira a {rpm:0} RPM: es una bomba de refrigeración líquida y no se puede desbloquear.";
        _userSaysNotPump = true;
        LockReason = null;
        Mode = FanMode.Bios;
        return null;
    }
    public string? Warning { get; private set; }
    public bool IsLocked => LockReason is not null;

    /// <summary>Último porcentaje que se ha pedido al chip, o null si manda la BIOS.</summary>
    public float? Target => _applied ? _lastTarget : null;

    /// <summary>Ha dado alguna lectura de RPM mayor que 0 desde que arrancó el servicio.</summary>
    public bool EverSpun => _hadRpm;

    /// <summary>Se ha detectado ahora como bomba: el servicio debe recordarlo.</summary>
    public bool PumpJustDetected { get; private set; }

    public int? IdentifySecondsLeft(DateTimeOffset now) =>
        _identifyUntil is { } until && until > now ? (int)Math.Ceiling((until - now).TotalSeconds) : null;

    /// <summary>Restaura la configuración guardada al arrancar. Un canal bloqueado se queda en BIOS.</summary>
    public void Restore(FanMode mode, float manualDuty, string? curveId = null)
    {
        ManualDuty = FanLimits.ClampDuty(manualDuty);
        Mode = IsLocked || !Enum.IsDefined(mode) ? FanMode.Bios : mode;
        CurveId = curveId;
        if (Mode == FanMode.Curve && CurveId is null)
            Mode = FanMode.Auto;
    }

    /// <returns>Mensaje de error, o null si se aceptó.</returns>
    public string? TrySetMode(FanMode mode, float? duty = null, string? curveId = null)
    {
        if (mode == FanMode.Curve && string.IsNullOrEmpty(curveId))
            return "Elige una curva.";
        if (mode == FanMode.Bios)
        {
            SetBios();
            return null;
        }
        if (IsLocked)
            return LockReason;
        if (duty is { } d)
            ManualDuty = FanLimits.ClampDuty(d);
        Mode = mode;
        CurveId = mode == FanMode.Curve ? curveId : null;
        Warning = null;
        _zeroSince = null;
        return null;
    }

    public string? TrySetManual(float duty) => TrySetMode(FanMode.Manual, duty);

    public void SetBios()
    {
        Mode = FanMode.Bios;
        Warning = null;
        _zeroSince = null;
    }

    /// <summary>Pasa a BIOS con un aviso (por ejemplo, porque otro ventilador de su grupo se ha parado).</summary>
    public void ForceBios(string warning)
    {
        Mode = FanMode.Bios;
        Warning = warning;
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
    /// <param name="thermalOverride">Temperatura alta: los canales controlados al 100 %.</param>
    /// <param name="sensorsLost">Sin temperatura de CPU desde hace un rato.</param>
    /// <param name="autoDuty">Porcentaje de la curva que sigue (modo general o la suya), o null si manda la BIOS.</param>
    /// <param name="fallPerTick">Puntos que puede bajar en este ciclo (ritmo de bajada de su curva).</param>
    public FanDecision Evaluate(DateTimeOffset now, float? rpm, float? duty, bool thermalOverride, bool sensorsLost,
        float? autoDuty = null, float fallPerTick = FallPerTick)
    {
        PumpJustDetected = false;
        if (rpm > 0)
            _hadRpm = true;

        // 1. Bomba.
        if (!IsLocked && CanBePump)
        {
            bool fast = rpm > FanLimits.PumpRpm;
            bool fullWithoutTach = !_userSaysNotPump && !_applied && _identifyUntil is null && duty >= 99f && (rpm is null || rpm < 1f);
            if (fast || fullWithoutTach)
            {
                // Lo que gira como una bomba se protege aunque el usuario dijera que no lo era.
                _userSaysNotPump = false;
                LockReason = fast
                    ? $"Gira a {rpm:0} RPM: es una bomba de refrigeración líquida. Solo se vigila, nunca se controla."
                    : NoTachReason;
                PumpJustDetected = true;
            }
        }
        if (IsLocked)
        {
            // Una bomba conocida que no da RPM ni las ha dado nunca es un conector vacío, no una bomba.
            if (CanBePump && !_hadRpm && rpm is 0f && LockReason == PumpReason)
                LockReason = NoTachReason;
            else if (rpm > 0 && LockReason == NoTachReason)
                LockReason = PumpReason;
            Mode = FanMode.Bios;
            _identifyUntil = null;
            return Release();
        }

        // 2. Identificar.
        bool controlled = Mode == FanMode.Manual || (FollowsCurve && autoDuty is not null);
        if (_identifyUntil is { } until)
        {
            if (now < until)
                return Apply(FanLimits.MaxDuty, duty);
            _identifyUntil = null;
            _smoothed = null;
            if (!controlled)
                return Release();
        }

        if (!controlled)
        {
            if (FollowsCurve)
                Warning = null;
            return Release();
        }

        bool manual = Mode == FanMode.Manual;

        // 3. Sin RPM o sin temperatura: en manual el canal pasa a BIOS; en Auto, solo mientras dure el problema.
        if (rpm is null)
        {
            const string message = "Sin lectura de RPM: ha vuelto a la BIOS por seguridad.";
            return manual ? BackToBios(message) : PauseAuto(message);
        }
        if (sensorsLost)
        {
            const string message = "Sin lectura de temperatura de la CPU: ha vuelto a la BIOS por seguridad.";
            return manual ? BackToBios(message) : PauseAuto(message);
        }

        // 4. Parado.
        if (rpm is 0f && _hadRpm)
        {
            _zeroSince ??= now;
            if (now - _zeroSince.Value >= TimeSpan.FromSeconds(FanLimits.StallSeconds))
                return BackToBios($"Se paró al {_lastTarget ?? ManualDuty:0} %: ha vuelto a la BIOS. Prueba un porcentaje o un modo más alto.");
        }
        else
        {
            _zeroSince = null;
        }

        // 5. Temperatura alta.
        if (thermalOverride)
            return Apply(FanLimits.MaxDuty, duty);

        if (manual)
            return Apply(ManualDuty, duty);

        Warning = null;
        return Apply(Smooth(autoDuty!.Value, fallPerTick), duty);
    }

    /// <summary>Al parar el servicio: devolver a la BIOS lo que se haya tocado (sin cambiar la configuración).</summary>
    public FanDecision Shutdown()
    {
        _identifyUntil = null;
        return Release();
    }

    private float Smooth(float target, float fallPerTick)
    {
        target = FanLimits.ClampDuty(target);
        _smoothed = _smoothed is { } current && target < current
            ? Math.Max(target, current - fallPerTick)
            : target;
        return MathF.Round(_smoothed.Value, MidpointRounding.AwayFromZero);
    }

    private FanDecision PauseAuto(string warning)
    {
        Warning = warning;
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
        bool needed = !_applied || _lastTarget != target || !FanLimits.Reached(duty, target);
        _applied = true;
        _lastTarget = target;
        return needed ? FanDecision.Set(target) : FanDecision.None;
    }

    private FanDecision Release()
    {
        _smoothed = null;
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
    private DateTimeOffset? _gpuMissingSince;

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
        // Quedarse sin lectura no significa que se haya enfriado: solo se quita la protección con un valor bajo de verdad.
        // Sin gráfica que mirar desde hace un rato (o nunca), manda solo el procesador.
        _gpuMissingSince = gpuTemp is null ? _gpuMissingSince ?? now : null;
        bool gpuGone = _gpuMissingSince is { } since && now - since >= TimeSpan.FromSeconds(FanLimits.SensorLossSeconds);
        bool cool = cpuTemp < FanLimits.CpuHotOff && (gpuGone || gpuTemp < FanLimits.GpuHotOff);
        if (hot)
            Override = true;
        else if (cool)
            Override = false;
    }
}
