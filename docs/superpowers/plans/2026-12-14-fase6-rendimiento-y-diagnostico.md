# Fase 6, primera entrega — plan

> Ejecución en esta conversación (executing-plans), rama `fase6-diagnostico`, CI lanzada a mano por paso; avance rápido a `main` al final.

**Spec:** `docs/superpowers/specs/2026-12-14-fase6-rendimiento-y-diagnostico-design.md`

## Global Constraints
- 0 Warning(s), 0 Error(s) en la CI; XAML validado con minidom; textos en español; cifras sin separador de miles.

## Review Focus
1. Proceso sin permiso para leer su memoria o fuera de Windows: `null`, nunca excepción. → Tarea 1.
2. Dos lecturas de CPU en el mismo instante (tiempo 0) o reloj hacia atrás: 0 %, sin dividir por cero. → Tarea 1.
3. Diagnóstico con el servicio parado (todo null): el texto se genera y lo dice. → Tarea 2.
4. Nombres con caracteres raros en dispositivos/ventiladores: salen tal cual, una línea por elemento. → Tarea 2.
5. Duty null (sin lectura) con objetivo: no cuenta como alcanzado ni como «subiendo». → Tarea 3.

### Task 1: Medir RAM y CPU (Core + servicio)
- Create `src/Aethervents.Core/Diagnostics/ProcessUsage.cs`: `static double? PrivateWorkingSetMb(Process? p = null)`; `sealed class CpuMeter { double Sample(TimeSpan cpuTotal, TimeSpan wall, int cores); }` (primera llamada → 0) y `static double Percent(TimeSpan cpuDelta, TimeSpan wallDelta, int cores)` (≤0 de tiempo → 0; resultado entre 0 y 100).
- `ServiceStatus(..., string? HardwareNote = null, double? MemoryMb = null, double? CpuPercent = null)`; `ServiceState.SetUsage(double? mb, double? cpu)`.
- `UsageMonitor : BackgroundService` (cada 5 s; registro cada 10 min con la media).
- Pruebas: `Percent(1 s, 10 s, 2) == 5`; `Percent(0, 0, 4) == 0`; `Percent(1 s, -1 s, 4) == 0`; `Percent(100 s, 1 s, 2) == 100`; `CpuMeter` primera muestra 0 y segunda con deltas; `PrivateWorkingSetMb()` en Windows > 0 o null fuera; `ServiceStatus` ida y vuelta con los dos campos y sin ellos.

### Task 2: Diagnóstico (Core) y apartado Rendimiento (UI)
- Create `src/Aethervents.Core/Diagnostics/DiagnosticReport.cs`: `static string Build(DiagnosticInput input)` con `record DiagnosticInput(string AppVersion, string Os, ServiceStatus? Service, SensorSnapshot? Sensors, FanStatus? Fans, LightingStatus? Lighting, double? AppMemoryMb, double? AppCpuPercent)`.
- Ajustes: grupo «Rendimiento» con servicio (RAM, CPU), app (RAM, CPU), objetivo, botón «Copiar diagnóstico» y aviso «Copiado».
- Pruebas: todo null → contiene «Servicio: no responde»; con datos → contiene versión, «4066 RPM» (sin separador), nombre de un canal y de un dispositivo; una línea por canal.

### Task 3: Tolerancia común de «subiendo»
- `FanLimits.DutyTolerance = 3f`, `static bool Reached(float? duty, float target)` (null → false); `FanChannelLogic` la usa; la tarjeta de Ventiladores dice «subiendo/bajando» solo si `duty` tiene valor y no se ha alcanzado.
- Pruebas: `Reached(29, 31)` verdadero; `Reached(27, 31)` falso; `Reached(null, 31)` falso.

### Task 4: Lista de pruebas y documentación
- `docs/Development/lista-de-pruebas.md`; arquitectura (Diagnóstico) y pendientes.
