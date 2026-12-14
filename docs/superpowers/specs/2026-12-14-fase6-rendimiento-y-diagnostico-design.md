# Fase 6, primera entrega: medir, diagnosticar y lista de pruebas

Fecha: 2026-12-14. Aprobado por el usuario en el chat («ok»).

## Para qué

Fase 6 = optimización y pruebas. Antes de optimizar hay que medir en la app real (el objetivo de menos de 50 MB solo se
midió en el prototipo de la Fase 0), y el usuario necesita una forma rápida de pasar datos de su equipo para arreglar
fallos sin que yo vea la pantalla.

## Objetivos

1. **Rendimiento en Ajustes:** RAM (memoria privada en uso, la misma medida de la Fase 0) y CPU del servicio y de la app,
   en vivo, con el objetivo «menos de 50 MB con la ventana cerrada».
2. **Registro del servicio:** cada 10 minutos apunta su RAM y su CPU media, para medir con la ventana cerrada.
3. **«Copiar diagnóstico»** en Ajustes: copia al portapapeles un texto con versión, Windows, CPU/GPU, estado del servicio,
   canales de ventilador (nombre, chip, %, objetivo, RPM, modo, bloqueo), dispositivos de luces (nombre, tipo, modos del
   dispositivo), OpenRGB y el consumo. Sin datos personales (ni usuario ni rutas).
4. **«Subiendo al N %» que nunca llega:** el servicio da por bueno ±3 puntos, la interfaz solo ±2; usar la misma tolerancia.
5. **Lista de pruebas** (`docs/Development/lista-de-pruebas.md`) con todo lo que está «sin probar», en orden.

## Fuera de esta entrega

Optimizar: se hará con los números que el usuario mande (si pasa de 50 MB o de un 1 % de CPU de media en reposo).

## Diseño

- Core `Diagnostics/ProcessUsage`: `PrivateWorkingSetMb()` con `GetProcessMemoryInfo` (`PROCESS_MEMORY_COUNTERS_EX2`),
  y `CpuMeter` (diferencia de tiempo de CPU entre dos lecturas / tiempo real / núcleos, 0–100).
- `ServiceStatus` gana `MemoryMb` y `CpuPercent` opcionales; un `UsageMonitor` del servicio mide cada 5 s y escribe en el
  registro cada 10 minutos.
- Core `Diagnostics/DiagnosticReport.Build(...)`: texto plano, cifras sin separador de miles.
- `FanLimits.DutyTolerance = 3` y `FanLimits.Reached(duty, target)`, usado por `FanChannelLogic` y por la tarjeta.

## Decisiones que tomé yo

- Medida de RAM: memoria privada en uso (Private Working Set), como en la Fase 0.
- El diagnóstico va al portapapeles (no a un archivo) para pegarlo en el chat.
