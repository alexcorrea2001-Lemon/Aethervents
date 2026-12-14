# Fase 5, primera entrega: perfiles y reglas por juego

Fecha: 2026-12-14. Aprobado por el usuario en el chat («me parece bien»).

## Para qué

Hoy todo se cambia a mano: el modo de los ventiladores (una curva o la BIOS) y las luces de cada dispositivo se quedan como
los dejes. El usuario quiere que, al abrir un juego, ventiladores y luces cambien solos a lo que tiene guardado para jugar, y
que al cerrarlo vuelvan a como estaban. Para eso hacen falta perfiles con nombre y reglas «este juego → este perfil».

## Objetivos

- **Perfiles.** Un perfil guarda, con un nombre, el modo de los ventiladores y el ajuste de luces de cada dispositivo.
  Se crean con «Guardar lo de ahora como perfil». Hay uno de partida, «Normal».
- **Reglas por juego.** «Cuando se abra *juego.exe*, usar el perfil *X*». El programa se elige de los que hay abiertos o
  buscando el .exe. Al cerrarlo vuelve lo que había. Con dos juegos abiertos manda el último que se abrió.
- **Funciona sin la ventana.** Lo hace el servicio, que mira cada pocos segundos qué programas hay abiertos.
- **Dónde se ve.** Pestaña nueva «Perfiles» (lista de perfiles y lista de reglas). En el Inicio y en la bandeja se puede
  cambiar de perfil a mano y se ve cuál está puesto y si lo ha puesto una regla.
- **Las protecciones de los ventiladores no cambian** aunque un perfil diga otra cosa (bomba > 2500 RPM bloqueada, paso a
  BIOS sin RPM o sin temperatura, etc.).
- También en esta fase (ya hecho el 14/12/2026): panel «Iluminación del dispositivo» más ancho (hasta 960 px).

## Fuera de esta entrega

- Reglas «inteligentes» por temperatura o carga («si la gráfica pasa de 75 °C, usar Silencio»): siguiente entrega.
- Guardar en el perfil la configuración de cada canal de ventilador (porcentaje fijo, curva propia por canal). El perfil
  solo cambia el **modo general** de ventiladores, que es lo que el usuario cambia desde Inicio y bandeja.
- Reglas por ventana en primer plano, por hora o por usuario.

## Lo que sería un fracaso aunque funcione

- Que al cerrar el juego las luces o los ventiladores no vuelvan a como estaban.
- Que el usuario no sepa por qué han cambiado sus luces (tiene que verse «lo puso la regla de *juego*»).
- Que pase lo de antes con el «ajuste general»: cambiar algo y que no se aplique sin saber por qué.

## Cómo está hecho hoy (lo que toca)

- Ventiladores: `FanController.SetActiveCurve` cambia `FanServiceData.ActiveCurveId` (null = BIOS), guardado en `fans.json`;
  las órdenes se encolan en `ServiceState.RunFanCommandAsync` y las ejecuta el hilo del hardware.
- Luces: `LightingSettings` (con `Custom` por dispositivo), guardado por `ServiceState.UpdateLightingSettings` en el archivo de
  iluminación; `LightingController` lo aplica.
- IPC: tipos en `IpcMessageTypes`, registrados en `IpcHandlers`; JSON con `AetherventsJson` (IPC) y `SettingsJson` (archivos).
- UI: pestañas en `MainViewModel.NavItems`; Inicio con tarjetas configurables (`DashboardLayout`); menú de la bandeja en
  `TrayIcon`.

## Enfoques considerados

- **A. Todo en el servicio (elegido).** Perfiles, reglas y detección de juegos viven en el servicio, con su propio archivo.
  Funciona con la ventana cerrada y es la misma idea que ventiladores y luces.
- B. Detección en la interfaz (bandeja). Más fácil de ver ventanas, pero si la app no está abierta no cambia nada.
- C. Perfiles en la interfaz y solo aplicar en el servicio. Duplica estado y se desincroniza.

## Diseño

### Datos (Core, `Aethervents.Core/Profiles`)

- `Profile { Id, Name, Fans: ProfileFans?, Lighting: LightingSettings? }`.
  - `ProfileFans { CurveId: string? }` (null = BIOS). Si `Fans` es null, el perfil no toca los ventiladores.
  - `Lighting` es una copia completa de `LightingSettings` (activar, ajuste de cada dispositivo, perfil de OpenRGB al
    desactivar). Si es null, el perfil no toca las luces.
- `GameRule { Id, Exe, Name, ProfileId, Enabled }`. `Exe` es solo el nombre del archivo («eldenring.exe»), sin ruta,
  comparado sin mayúsculas. `Name` es el nombre que se muestra (por defecto, el del ejecutable sin «.exe»).
- `ProfileData { Profiles, Rules, ManualProfileId, Restore: ProfileSnapshot? }` guardado en `profiles.json` del servicio.
- Límites: 20 perfiles, 50 reglas, nombres de 1 a 40 caracteres. Siempre hay al menos un perfil; «Normal» se crea con lo
  que haya en el primer arranque.

### Motor de reglas (Core, sin hardware, con pruebas)

`GameRuleEngine` recibe en cada vuelta la lista de nombres de procesos abiertos y devuelve qué perfil manda:

- Lleva el orden en que aparecieron los juegos con regla activa. Manda el último que apareció y sigue abierto.
- Cuando el primer juego aparece y no había ninguno, se toma una **foto** (`ProfileSnapshot`: modo de ventiladores y luces
  de ese momento) y se aplica el perfil de la regla.
- Al cambiar el juego que manda, se aplica su perfil.
- Cuando ya no queda ningún juego con regla, se vuelve a la foto y se borra.
- La foto se guarda en `profiles.json`: si el servicio se reinicia con un juego abierto, al cerrarlo se sigue volviendo bien.
- Si el usuario cambia cosas a mano durante el juego, se aplican; al cerrar el juego se vuelve igualmente a la foto
  (lo de antes de jugar).

### Servicio

- `ProfileController` (servicio en segundo plano): cada 3 s lee los procesos (`Process.GetProcesses`, solo nombres), pasa
  la lista al motor y aplica lo que diga. Aplicar = `SetActiveCurve` por la cola de ventiladores + `UpdateLightingSettings`.
- Elegir un perfil a mano: aplica el perfil y lo deja como `ManualProfileId`. Si hay un juego con regla abierto, el cambio
  manual se aplica y la foto se queda como estaba.
- Si un perfil apunta a una curva que se borró, su parte de ventiladores pasa a «no cambiar».
- IPC nuevo: `profiles.status` (perfiles, reglas, perfil en uso, si lo puso una regla y cuál), `profiles.apply`,
  `profiles.save` (crear, renombrar o «actualizar con lo de ahora»), `profiles.delete`, `profiles.rules.set`.

### Interfaz

- **Pestaña «Perfiles»** (entre Iluminación y Ajustes):
  - Arriba: «En uso: *Juego*, lo puso *Elden Ring*» o «En uso: *Normal*».
  - Tarjeta **Perfiles**: cada uno con su nombre y un resumen («Ventiladores: Silencio · Luces: Arcoíris»), y botones Usar,
    Actualizar con lo de ahora, Renombrar y Borrar. Al guardar se puede marcar «no cambiar ventiladores» o «no cambiar luces».
    Botón «+ Guardar lo de ahora como perfil».
  - Tarjeta **Reglas por juego**: cada regla con el nombre del juego, un desplegable con el perfil, un interruptor y
    borrar. «+ Añadir juego» abre una lista de los programas abiertos con ventana y un botón «Buscar .exe».
- **Inicio:** tarjeta «Perfil» (como las demás tarjetas configurables) con el perfil en uso y un desplegable para cambiarlo.
- **Bandeja:** submenú «Perfil» con los perfiles (marcado el que está en uso).

## Decisiones que tomé yo (para revisar)

- El perfil solo cambia el modo general de ventiladores, no cada canal.
- Cada perfil puede «no cambiar» ventiladores o luces.
- Al cerrar el juego se vuelve a lo de antes de jugar aunque hayas cambiado algo a mano durante la partida.
- La foto de antes de jugar sobrevive a un reinicio del servicio.
- Una curva borrada deja la parte de ventiladores del perfil en «no cambiar».
- Comprobación cada 3 s; solo se leen nombres de procesos (no toca los juegos ni los anticheat).

## Lo que queda al constructor

Iconos, textos exactos, orden de los botones, cómo se ve la lista de programas abiertos, y el detalle de los mensajes IPC.
