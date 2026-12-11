# Iluminación por dispositivo y tarjeta en Inicio (diseño corto)

Fecha: 2026-12-11. Estado: pendiente de aprobación.

## Para qué

Hoy todos los dispositivos llevan el mismo efecto. José quiere que cada dispositivo (placa, gráfica…) pueda tener su modo completo (Apagada, Estático, Respiración, Arcoíris, Temperatura) con su color, brillo, velocidad, fuente de temperatura y tramos; por ejemplo, la placa siguiendo la CPU y la gráfica la GPU. Y quiere cambiar las luces rápido desde Inicio.

## Objetivos

- Un **ajuste general** y, por dispositivo, **«Igual que el general»** o **«Personalizado»** con el modo completo.
- Si nada está personalizado, todo funciona como ahora (un solo cambio afecta a todos).
- Tarjeta **Iluminación** en Inicio, que se puede ocultar y mover desde «Personalizar».

## No objetivos

- Color distinto por zona o por LED dentro de un dispositivo.
- Usar los efectos propios del hardware (modos de OpenRGB).
- Perfiles de luz con nombre (encaja mejor en la Fase 5).

## Antigoales

- Que un `lighting.json` de la primera entrega se pierda o cambie de comportamiento al actualizar.
- Más consumo de CPU apreciable que hoy con dos o tres dispositivos.

## Enfoques considerados

- **A. General + personalizar por dispositivo (elegido por José).** Cambiar todo a la vez sigue siendo un solo cambio; personalizar es opcional y se deshace con «Volver al general».
- B. Cada dispositivo con su ajuste y sin general: obliga a ir uno por uno o a un «Copiar a todos».
- C. Perfiles de luz asignados a dispositivos: sobra para pocos dispositivos y se cruza con la Fase 5.

## Cómo se hace

**Core.** Los campos del efecto (Modo, Color, Brillo, Velocidad, Fuente, Tramos, Paso suave) pasan a una clase `LightingEffect`. `LightingSettings` conserva esos mismos campos en la raíz como ajuste general (el JSON de la primera entrega sigue valiendo) y añade `Custom`: diccionario clave de dispositivo → `LightingEffect`. Una función pura `EffectFor(key)` devuelve el personalizado o el general. `Normalize` y `Clone` cubren `Custom` (quita claves vacías y normaliza cada efecto). Pruebas para todo ello.

**Servicio.** El bucle calcula el color de cada dispositivo con su propio efecto; el suavizado del modo Temperatura y el último color enviado se guardan por dispositivo. El ritmo del bucle es el del efecto más exigente entre los dispositivos activos (25 Hz si alguno anima; si no, el actual). Solo se envía a un dispositivo cuando su color cambia, más el reenvío cada 10 s. `LightingDeviceInfo` añade `Custom` (bool), `Mode` y `CurrentColor`, para que la interfaz pinte cada uno.

**Pestaña Iluminación.** La tarjeta de modo actual se llama «General». La lista de dispositivos muestra un punto con su color actual, su modo y «General» o «Propio», su interruptor y un lápiz. El lápiz abre un panel lateral (como el de los ventiladores) con «Igual que el general / Personalizar» y, al personalizar, el mismo editor completo que el general, empezando con una copia del general. «Volver al general» borra el personalizado.

**Inicio.** Nueva tarjeta `lighting` en `DashboardLayout` (se añade sola a los `ui.json` existentes). Contiene: interruptor «Controlar las luces», botones de modo con el mismo estilo que los del modo de los ventiladores (cambian el ajuste general), y una línea por dispositivo activo con punto de color, nombre y modo. Si hay personalizados, una nota: «N con ajuste propio». Pulsar un dispositivo lleva a Iluminación con su panel abierto. Sin conexión con OpenRGB, la tarjeta lo dice y ofrece «Abrir OpenRGB».

**Bandeja.** El submenú Iluminación sigue cambiando el ajuste general.

## Lo que queda al constructor

Textos exactos, tamaños y el orden fino de la tarjeta de Inicio, siguiendo el estilo de las tarjetas A2 existentes.
