# Arquitectura

Aethervents se divide en una interfaz sin privilegios y un servicio de Windows, que es el único componente con privilegios elevados y el único que tocará el hardware.

```text
Aethervents.exe (interfaz WPF, usuario normal)
        │  canal IPC local: \\.\pipe\Aethervents.Service.v1
        ▼
Aethervents.Service.exe (servicio de Windows, LocalSystem)
        │
        ├── LibreHardwareMonitor + PawnIO → sensores y ventiladores (Fase 2 y 3)
        └── OpenRGB (proceso aparte, SDK de red) → iluminación (Fase 4)
```

## Proyectos

| Proyecto | Destino | Función |
| --- | --- | --- |
| `Aethervents.Core` | .NET 10 | Ajustes, protocolo IPC, utilidades. Sin dependencias externas |
| `Aethervents.Service` | .NET 10 Windows | Servicio de Windows: canal IPC, ajustes del equipo, recorte de memoria |
| `Aethervents.UI` | .NET 10 Windows (WPF) | Ventana, navegación, temas, Settings, bandeja del sistema |
| `Aethervents.Core.Tests` | .NET 10 | Pruebas unitarias de Core |

Los proyectos `Hardware`, `Monitoring`, `Profiles`, `Automation` y `Diagnostics` de la especificación se crean en la fase que los necesita, para no mantener proyectos vacíos.

## Canal IPC

- **Transporte:** canalización con nombre local `Aethervents.Service.v1`. El sufijo de versión permite cambiar el protocolo sin romper instalaciones.
- **Formato:** un objeto JSON por línea, UTF-8, máximo 256 KB por mensaje. Serialización generada en compilación (sin reflexión).
- **Solicitud:** `{"id":1,"type":"status","payload":...}`. **Respuesta:** `{"id":1,"ok":true,"error":null,"payload":...}`.
- **Tipos actuales:** `ping`, `status`, `settings.get`, `settings.set`, `sensors.get` (última lectura), `sensors.history` (hasta 8 sensores, 10 s a 10 min), `fans.status`, `fans.set`, `fans.identify`, `fans.active`, `fans.join`, `fans.curve.save`, `fans.curve.delete`, `fans.release`, `lighting.status`, `lighting.set` y `lighting.rescan`.
- **Errores:** el servicio nunca devuelve detalles internos; solo «Error interno del servicio.» o el mensaje de una validación.

### Seguridad del canal

- Acceso solo para usuarios autenticados del equipo; el acceso por red está denegado.
- El servicio crea la canalización con `FirstPipeInstance`: si otro proceso se adelantó con el mismo nombre, el servicio no arranca el canal y lo registra como crítico.
- Máximo 4 conexiones a la vez y 30 s de inactividad por conexión.
- **Pendiente (antes de las órdenes de hardware, Fase 3):** que la interfaz compruebe que el otro extremo es el servicio instalado, y decidir qué usuarios pueden cambiar el control de ventiladores.

## Sensores (Fase 2)

- `HardwareMonitor` abre LibreHardwareMonitor (CPU, GPU, memoria, placa y discos) y lee todo al intervalo configurado. Es el único hilo que toca el hardware; el control de ventiladores de la Fase 3 irá en ese mismo hilo.
- Solo se envían temperaturas, ventiladores, carga, frecuencias, consumo, voltajes, control y datos. Una lectura de 250 sensores ocupa unos 32 KB.
- **Lecturas imposibles** (`SensorRules`): temperaturas fuera de 10–125 °C, ventiladores por encima de 10 000 RPM, cargas fuera de 0–100 % o voltajes fuera de 0–30 V se tratan como «sin lectura». Así desaparecen las sondas sin conectar de la placa de referencia (7 °C y −12 °C).
- **Historial reciente:** búfer circular en memoria de 10 minutos por sensor (unos 250 KB). Cambiar el intervalo lo reinicia.
- **Valores que no son lecturas:** el servicio descarta «Distance to TjMax» (margen hasta el límite del procesador) y «Warning/Critical Temperature» (umbrales de los discos), que parecerían temperaturas altas.
- **Memoria:** el Dashboard usa «Total Memory» (física). «Virtual Memory» suma el archivo de paginación y los módulos solo informan de su capacidad.
- **Aviso de hardware:** si la placa aparece sin su chip Super I/O, el estado del servicio avisa de que falta PawnIO.
- La interfaz pide datos solo mientras Dashboard o Monitoring están en pantalla; con la ventana cerrada no hay tráfico.
- **Personalización (interfaz):** `%AppData%\Aethervents\sensors.json` guarda por sensor (por su Id) un nombre propio, si se muestra u oculta y, en ventiladores, su función (caja, CPU/radiador, bomba, sin conectar). Los sensores técnicos o repetidos se ocultan por defecto con reglas (`SensorNaming`); el usuario puede forzar lo contrario. El control de un ventilador toma el nombre de su ventilador más « (control)». Se guarda al cerrar el editor de la fila.
- **Pendiente (segunda entrega de la Fase 2):** historial de 7 días en disco, alertas con notificación, exportación CSV, renombrar y ocultar sensores (los de la placa se llaman `Temperature #1`, `Fan #2`...).

## Control de ventiladores (Fase 3, primera entrega)

- `FanController` (servicio) descubre los canales del chip Super I/O y los empareja con su sensor de RPM por índice. Solo lo usa el hilo de `HardwareMonitor`; las órdenes por IPC (`fans.set`, `fans.identify`, `fans.release`) se encolan y despiertan ese hilo, que las aplica en el acto. `fans.status` lee el último estado publicado.
- Las decisiones de seguridad son lógica pura en Core (`FanChannelLogic`, `ThermalGuard`), con pruebas:
  1. **Bomba:** más de 2500 RPM, o al 100 % sin RPM con la BIOS al mando, o ya conocida → bloqueada para siempre y devuelta a la BIOS. Las bombas reconocidas se guardan en `%ProgramData%\Aethervents\fans.json`.
  2. **Identificar:** 100 % durante 10 s y vuelta a lo que tenía.
  3. **Sin temperatura de CPU** durante 10 s → los canales en manual vuelven a la BIOS.
  4. **Ventilador parado** en manual durante 6 s → vuelve a la BIOS con un aviso.
  5. **Temperatura alta** (CPU ≥ 90 °C o GPU ≥ 85 °C, hasta bajar de 80/75 °C) → los canales en manual al 100 %.
- Manual va del 20 % al 100 % (los que se paran a tan poca velocidad vuelven a la BIOS por la regla de «parado»). Un canal que nunca se ha tocado no recibe ninguna orden. Si la BIOS pisa el valor, se vuelve a escribir.
- **Curvas (como en Fan Control):** biblioteca con 4 curvas de serie (Silencioso, Equilibrado, Rendimiento, Máximo; no se cambian ni se borran, se pueden duplicar) y hasta 20 propias, cada una con nombre, puntos (2–8, 20–100 %) y temperatura a la que reacciona: según el ventilador (la gráfica a la GPU, el resto a la más alta), la más alta, la CPU o la GPU. Se guardan en `fans.json` (`fans.curve.save`, `fans.curve.delete`).
- **Qué sigue cada ventilador:** el modo general (`Auto`, valor inicial), una curva concreta (`Curve`), un porcentaje fijo (`Manual`) o la BIOS. El modo general es una curva de la biblioteca o BIOS (`fans.active`; también desde la bandeja). En Auto/Curva el porcentaje sube en el acto y baja como mucho 3 puntos por ciclo. Sin RPM o sin temperatura, un canal que sigue una curva pasa a la BIOS solo mientras dure el problema. Al borrar una curva, quien la seguía pasa al modo general; si era la del modo general, este pasa a BIOS.
- **Guardado:** modo general, curvas y configuración de cada canal en `fans.json`; se restauran al arrancar. Los `fans.json` del formato anterior (modos fijos y «Personalizado») se migran solos.
- **Bandeja:** clic derecho → Ventiladores → BIOS o cualquier curva.
- **Grupos (unir ventiladores):** `fans.join` une un canal a otro que manda (mismo chip, sin bloquear, un solo nivel; `FanGroupRules`). Las órdenes al que manda se copian a los unidos; si la seguridad devuelve uno a la BIOS, todo el grupo pasa a la BIOS. La interfaz muestra una tarjeta por grupo con las RPM de todos.
- **Ocultos:** la interfaz oculta sola los canales de la placa que no han girado desde que arrancó el servicio (`EverSpun`), y el usuario puede ocultar o mostrar cualquiera (`fan:<id>` en `sensors.json`). Se aplica en Ventiladores y en el Inicio.
- Al parar el servicio, todo lo tocado vuelve a la BIOS; al arrancar de nuevo, se restaura la configuración guardada.
- La interfaz avisa si el programa Fan Control está abierto, porque los dos se pelearían por el mismo chip.
- **Gráfica (NVIDIA):** sus ventiladores son canales más (`IsGpu`). En Auto siguen la temperatura de la GPU; controlados nunca bajan del 30 %, así que se evita el arranque y parada continuos del modo 0 RPM. En BIOS la gráfica recupera su control de fábrica. No se les aplica la regla de la bomba (pueden pasar de 2500 RPM). La interfaz avisa si MSI Afterburner está abierto.
- **No incluido aún:** gráficas AMD e Intel y que la función «Bomba» elegida en Monitoring bloquee también el canal en el servicio.

## Iluminación (Fase 4)

- **OpenRGB hace de puente con el hardware.** El servicio se conecta a su servidor SDK (TCP, `127.0.0.1:6742`) y le manda colores; no toca los chips de luz directamente. El cliente del protocolo está escrito en Aethervents (`OpenRgbProtocol` en Core, probado sin red; `OpenRgbClient` en el servicio) y negocia hasta la versión 4 del protocolo.
- **Desactivada no toca nada.** Con «Controlar las luces» apagado, el servicio se desconecta y OpenRGB queda libre para el perfil del usuario.
- **Quién abre OpenRGB.** La app, no el servicio: si la iluminación está activa, OpenRGB no responde y el usuario indicó la ruta de `OpenRGB.exe`, la app lo abre minimizado con `--server --startminimized`. Así se ejecuta con el usuario y no como SYSTEM, y un usuario sin permisos no puede hacer que el servicio ejecute un programa.
- **Modos:** Apagada, Estático, Respiración, Arcoíris y Temperatura. Respiración y Arcoíris se calculan en el servicio y se envían 25 veces por segundo; Estático solo al cambiar (y se reenvía cada 10 s). En Temperatura el color va hacia el nuevo poco a poco.
- **Temperatura por tramos:** hasta 6 tramos sin solapes; el último no tiene límite. Con «paso suave», a ±3 °C de cada límite se mezclan los dos colores. Sigue la CPU, la GPU o la más alta. Lógica pura en `LightingEffects`.
- **General y por dispositivo:** los campos del efecto en la raíz de `LightingSettings` son el ajuste general; `Custom` guarda, por clave de dispositivo, un `LightingEffect` propio (modo, color, brillo, velocidad, fuente, tramos, paso suave). `EffectFor(clave)` da el propio o el general. Los propios se conservan aunque el dispositivo no esté conectado. En la interfaz ya no hay «ajuste general»: cada dispositivo se edita con todo su ajuste (al primer cambio se le crea el propio), «Aplicar a todos» copia el de uno al resto (`ApplyToAll`) y el modo de Todos a la vez, el Inicio y la bandeja cambian solo el modo de todos (`SetAllMode`, cada uno conserva color, brillo y tramos). El general de fondo solo lo siguen los dispositivos que aparezcan nuevos y no se muestra.
- **Bucle por dispositivo:** `LightingFrame` (Core, puro) calcula el color de cada dispositivo con su efecto y su fuente de temperatura, suaviza el modo Temperatura por separado y da la espera de la siguiente vuelta según el efecto más exigente (40 ms animados, 150 ms Temperatura, 1 s el resto). El estado publica el color, el modo y si es propio para cada dispositivo.
- **Dispositivos:** todos activados salvo la memoria RAM, que va apagada por defecto (fuera de la v1.0 por el riesgo del bus SMBus). Placa y gráfica están probadas; el resto se marca «No probado».
- **Efectos del hardware (modo «Del dispositivo»):** por dispositivo, el usuario puede elegir uno de los modos de fábrica que OpenRGB le declara (todos menos «Direct»). El servicio manda a OpenRGB la orden de cambio de modo (`UpdateMode`) con los mismos campos que el modo trae en la lista de dispositivos, con la velocidad (1–10 repartida entre su mínimo y su máximo, también si está invertido), el brillo y el color puestos (`HardwareEffects`, Core, probado sin red). Se envía una vez y otra cuando cambia, no cada vuelta, así que no gasta CPU ni escribe de más en el dispositivo. En los modos «por LED» manda después el color a todos los LED. Si el dispositivo no conoce el modo guardado, se queda en el color fijo. No existe en el ajuste general.
- **Perfil al dejar de controlar:** `RestoreProfile` en `lighting.json` (nombre de un perfil de OpenRGB, por defecto ninguno). Al desactivar «Controlar las luces» el servicio pide a OpenRGB que cargue ese perfil antes de desconectarse (protocolo 2 o superior). La lista de perfiles se pide al conectar y al volver a buscar dispositivos, y viaja en el estado.
- **Otros programas de luces:** la interfaz avisa en Iluminación (solo con el control activado) si hay procesos de Armoury Crate, RGB Fusion o Gigabyte Control Center; se comprueba cada 5 s mientras la pantalla está abierta.
- **Ajustes:** `%ProgramData%\Aethervents\lighting.json` (servicio). La ruta de OpenRGB va en `ui.json` (usuario).

## Perfiles y reglas por juego (Fase 5, primera entrega)

- **Datos (Core, `Aethervents.Core/Profiles`):** un `Profile` guarda el modo general de ventiladores (`ProfileFans.CurveId`, null = BIOS) y una copia de `LightingSettings`; cualquiera de las dos partes en null significa «no cambiar». `GameRule` une un ejecutable (`eldenring.exe`, sin ruta y en minúsculas) con un perfil. Todo vive en `ProfileData`, guardado por el servicio en `profiles.json` (20 perfiles y 50 reglas como mucho; siempre queda uno). Borrar un perfil borra sus reglas; una curva borrada deja la parte de ventiladores en «no cambiar».
- **Motor (`GameRuleEngine`, Core, probado sin hardware):** recibe cada vuelta los nombres de proceso y devuelve la regla que manda: la del último juego que se abrió y sigue abierto. `Plan` dice qué hacer en cada cambio: al abrir el primer juego, foto de antes de jugar (`ProfileSnapshot`) y aplicar su perfil; al cambiar de juego, aplicar el nuevo; sin juegos, volver a la foto. La foto se guarda en el archivo, así que un reinicio del servicio con el juego abierto no la pierde.
- **Servicio (`ProfileController`):** cada 3 s lee los procesos (solo nombres) y aplica lo que diga el motor: el modo de ventiladores por la cola del hilo del hardware (`SetActiveCurve`, con todas sus protecciones) y las luces con `UpdateLightingSettings`. Crea el perfil «Normal» con lo de ahora en cuanto los ventiladores están listos (o tras 30 s sin ellos). Elegir un perfil a mano lo pone en el acto; si había un juego con regla, al cerrarlo se vuelve igualmente a lo de antes de jugar.
- **IPC:** `profiles.status`, `profiles.apply`, `profiles.save` (crear, renombrar o «actualizar con lo de ahora»), `profiles.delete` y `profiles.rules.set` (lista entera); todas responden `ProfileStatus` (perfiles, reglas, perfil en uso y el juego cuya regla lo puso).
- **Reglas por temperatura (segunda entrega):** `TemperatureRule` («si la más alta / el procesador / la gráfica pasa de X °C, usar el perfil P»; límite de 40 a 100 °C, hasta 10). `TemperatureRuleEngine` (Core, probado sin hardware) las activa cuando la temperatura se mantiene por encima del límite 10 s seguidos y las quita cuando baja 5 °C por debajo; sin lectura de temperatura no cambia nada; con varias manda el límite más alto. El `ProfileController` pasa las temperaturas (las mismas que lee la iluminación) y elige `calor ?? juego`: la regla de temperatura se convierte en una regla sin ejecutable (`ToActiveRule`) y así el cambio de perfil, la foto de antes y la vuelta son los mismos que con los juegos. IPC: `profiles.temp.set` (lista entera); `ProfileStatus` lleva `TemperatureRules` como campo opcional.
- **Interfaz:** pestaña Perfiles (perfil en uso, lista de perfiles con Usar, Actualizar, Renombrar y Borrar; reglas por juego con su perfil, interruptor y «Añadir juego» desde los programas abiertos o buscando el .exe), tarjeta «Perfil» en el Inicio y submenú «Perfil» en la bandeja.

## Ajustes

| Archivo | Ámbito | Escribe | Contenido |
| --- | --- | --- | --- |
| `%AppData%\Aethervents\ui.json` | Usuario | Interfaz | Tema, acento, animaciones, idioma, inicio con Windows, cierre, notificaciones |
| `%ProgramData%\Aethervents\service.json` | Equipo | Servicio | Intervalo de sensores (2 s por defecto), retención del historial |

Escritura atómica (archivo temporal y reemplazo). Un archivo dañado se aparta como `*.danado-<fecha>` y se usan los valores predeterminados. El instalador debe limitar la carpeta de `%ProgramData%\Aethervents` a administradores y al sistema.

## Memoria

Configuración validada en la Fase 0 (22,4 MB estables en 60 minutos):

- Recolector de basura de estación de trabajo, no concurrente; sin PGO dinámico.
- Código precompilado (ReadyToRun) al publicar.
- Un minuto después de arrancar, el servicio libera la memoria usada solo en el inicio.
- La interfaz destruye la ventana al cerrarla y libera su memoria; solo queda el icono de la bandeja.

## Interfaz

- Secciones: Inicio, Ventiladores, Iluminación, Monitorización, Perfiles y Ajustes. Cada vista se crea al entrar en ella. Monitoring mantiene fija su gráfica y desplaza solo la lista de sensores; Ventiladores e Iluminación se desplazan solas para que su panel lateral quede fijo; las demás se desplazan enteras.
- Tema oscuro (predeterminado) o claro; barra de título de Windows 11 a juego.
- Color de acento configurable; los colores de alertas (correcto, aviso, crítico) son independientes del acento.
- Una sola instancia: abrir Aethervents otra vez muestra la ventana existente.
- Inicio con Windows en `HKCU\...\Run` con el argumento `--bandeja` (arranca sin ventana).

## Menú de la bandeja

Clic derecho en el icono de la bandeja: cambio rápido de modo sin abrir la ventana. Cada submenú aparece cuando su fase existe.

```text
Ventiladores  ▸  Silent · Balanced · Performance · Extreme Cooling   (Fase 3)
Iluminación   ▸  Apagada · Estático · Respiración · Arcoíris · Temperatura · No controlar las luces
──────────
Abrir Aethervents
Salir
```

## Actualizaciones dentro de la aplicación (previsto, Fase 7)

1. Al arrancar, y como mucho una vez al día, la aplicación consulta la última versión publicada en GitHub Releases.
2. Si hay una versión nueva, avisa con una notificación y en Settings, con las novedades.
3. Si el usuario acepta, descarga el instalador dentro de la aplicación, con barra de progreso.
4. Antes de ejecutarlo comprueba la huella SHA-256 publicada junto a la versión y la firma digital (SignPath). Si algo no coincide, lo descarta y avisa.
5. Ejecuta el instalador en modo silencioso: detiene el servicio, reemplaza los archivos, vuelve a arrancar el servicio y abre la aplicación.

Requisito: el repositorio debe ser público. Con un repositorio privado, la aplicación instalada en otros equipos no puede consultar las versiones.
