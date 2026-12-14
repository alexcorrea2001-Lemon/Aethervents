# Fase 5, segunda entrega: reglas por temperatura

Fecha: 2026-12-14. Aprobado por el usuario en el chat («ok»). Continúa `2026-12-14-fase5-perfiles-y-reglas-design.md`.

## Para qué

Que Aethervents cambie solo de perfil cuando algo se calienta («si la gráfica pasa de 75 °C, usar Silencio / Máximo») y
vuelva a lo de antes cuando se enfría. Cierra la Fase 5 (perfiles inteligentes).

## Objetivos

- **Regla por temperatura:** «Si *[la más alta / el procesador / la gráfica]* pasa de *X* °C, usar el perfil *P*».
  Con interruptor y borrado. Hasta 10 reglas. Límite entre 40 y 100 °C.
- **Sin parpadeo:** salta solo si la temperatura se mantiene **por encima** del límite 10 s seguidos; se quita solo cuando
  baja a **5 °C por debajo** del límite (con límite 75, vuelve por debajo de 70). Entre 70 y 75 no cambia nada.
- **Varias reglas:** si saltan varias, manda la del límite más alto.
- **El calor manda sobre el juego:** si hay una regla de temperatura activa, su perfil se pone aunque haya un juego con regla
  abierto. Cuando se enfría y el juego sigue abierto, vuelve el perfil del juego.
- **Al terminar todo** (ni temperatura ni juego) vuelve a lo de antes de que actuara ninguna regla (la misma foto).
- **Se ve por qué:** «En uso» de Perfiles, tarjeta del Inicio y bandeja dicen «Lo puso la regla de temperatura de la
  gráfica (75 °C)».
- Las protecciones de ventiladores no cambian (todo pasa por `SetActiveCurve`).

## Fuera de esta entrega

Reglas por carga, por hora o con varias condiciones juntas; avisos con notificación al saltar una regla.

## Lo que sería un fracaso aunque funcione

- Que el perfil cambie de ida y vuelta cada pocos segundos alrededor del límite.
- Que un pico de un segundo active un perfil.
- Que al enfriarse no vuelva lo anterior (perfil del juego o la foto).
- Que, sin lectura de temperatura (sensor sin dato), se quite o se ponga una regla por error: sin dato, el estado se mantiene.

## Diseño

### Datos (Core, `Aethervents.Core/Profiles`)

- Se reutiliza `LightingSource` (`Max`, `Cpu`, `Gpu`) y `LightingEffects.Temperature(source, cpu, gpu)`.
- `TemperatureRule { Id, Source: LightingSource, LimitC: float, ProfileId, Enabled }`.
  - `Describe()` → «temperatura de la gráfica (75 °C)» / «del procesador» / «más alta» según la fuente.
  - `ToActiveRule()` → `GameRule { Id = "temp:" + Id, Exe = "", Name = Describe(), ProfileId }`: así el `Plan` y la foto de la entrega anterior sirven sin cambios.
- `ProfileData.TemperatureRules`; `Normalize` (límite a 40–100, Ids, perfil existente, máximo 10, fuente válida, borra las que apuntan a un perfil que no existe); `DeleteProfile` borra también sus reglas de temperatura; `Clone` las copia.
- `TemperatureRuleLimits { MaxRules = 10; MinLimit = 40; MaxLimit = 100; Hysteresis = 5; HoldSeconds = 10 }`.

### Motor (Core, sin hardware, con pruebas)

`TemperatureRuleEngine.Step(float? cpu, float? gpu, IReadOnlyList<TemperatureRule> rules, TimeSpan now) → TemperatureRule?`:

- Por regla activa en la lista (las desactivadas o borradas pierden su estado): `t = LightingEffects.Temperature(source, cpu, gpu)`.
- `t` null: no cambia nada de esa regla.
- `t > limit`: si ya está activa, sigue; si no, empieza a contar (`since`) y se activa cuando `now - since >= 10 s`.
- `t <= limit - 5`: se desactiva y borra el contador.
- Entre `limit - 5` y `limit` (inclusive el límite): si está activa, sigue; si no, el contador se reinicia (tiene que ser seguido).
- Devuelve la activa de mayor `LimitC` (a igualdad, la primera de la lista), o null.

### Servicio

`ProfileController` (ya existente): cada vuelta pasa temperaturas (las de `state.GetSnapshot()` como hace `LightingController`) al motor; `winner = temperatura?.ToActiveRule() ?? juego`; el resto (Plan, foto, aplicar, volver) igual que ahora. IPC nuevo `profiles.temp.set` (lista entera de reglas de temperatura); `ProfileStatus` gana `TemperatureRules` (opcional, para no romper nada). La nota pasa a «Perfil puesto por la regla de {RuleName}».

### Interfaz

Tarjeta **«Reglas por temperatura»** en la pestaña Perfiles, debajo de «Reglas por juego»: cada regla con «Si», desplegable de fuente (La más alta / Procesador / Tarjeta gráfica), «pasa de» + cuadro de grados (°C), «usar» + desplegable de perfil, interruptor y borrar. «+ Añadir regla de temperatura» crea una con la más alta (`Max`), 80 °C y el primer perfil que no esté en uso. Texto de ayuda con el margen de 5 °C y los 10 s.

## Enfoques considerados

- **A. Reutilizar el `Plan` con una regla de juego «disfrazada» (elegido):** cambio pequeño, la foto y el volver ya probados; coste: un adaptador `ToActiveRule`.
- B. Cambiar `Plan` a un tipo común: más limpio pero obliga a reescribir pruebas ya verdes sin ganar comportamiento.

## Decisiones que tomé yo (para revisar)

- El calor manda sobre el juego (confirmado por el usuario al aprobar).
- Margen de 5 °C y espera de 10 s fijos (no configurables en esta entrega).
- Límite entre 40 y 100 °C; 10 reglas.
- Sin lectura de temperatura, el estado de la regla no cambia.
- La nota de la bandeja/Inicio usa el nombre de la regla («temperatura de la gráfica (75 °C)»).
