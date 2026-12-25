# Plan de mejoras de Aethervents

Revisión de la app tal como está el 15/12/2026, después de la versión 1.1 y de las mejoras de notificaciones, gráficas y «No es una bomba».
Solo es un planteamiento: no se ha cambiado código. Cada mejora dice qué pasa hoy, qué se propone, cuánto trabajo es y con qué prioridad.

**Esfuerzo:** S = unas horas · M = uno o dos días · L = varios días.
**Prioridad:** Alta = afecta a la seguridad o a cualquiera que use la app · Media = mejora clara · Baja = cuando haya tiempo.

---

## A. Seguridad y confianza

### A1. El actualizador no comprueba lo que descarga · Alta · S
- **Hoy:** «Descargar e instalar» solo mira que el archivo venga de github.com por HTTPS. Después lo ejecuta con permiso de administrador. No comprueba que el archivo sea el que se publicó ni que no se haya dañado al bajarlo.
- **Propuesta:** la CI publica junto al instalador un archivo con su huella SHA-256, y la app compara la huella antes de ejecutarlo. Cuando el instalador esté firmado (A2), la app comprueba además la firma de Windows y el nombre del editor.
- **Por qué:** es el único punto en el que la app ejecuta algo descargado de internet como administrador.

### A2. Instalador sin firmar · Alta · M (la mayor parte es espera)
- **Hoy:** al abrir el instalador sale la pantalla azul de SmartScreen y el aviso de «Editor desconocido». Esto echa para atrás a cualquiera que no seas tú.
- **Propuesta:** pedir la firma gratuita de SignPath Foundation, ahora que el repositorio es público. La solicitud la haces tú. Después se conecta a la CI para que firme el instalador, la app y el servicio en cada versión.
- **Ojo:** con SignPath, el editor que aparece en Windows es «SignPath Foundation». Tienen normas propias, como no incluir código cerrado.

### A3. Cualquier usuario del equipo puede mandar sobre los ventiladores · Media · M
- **Hecho en 1.2 (lo delicado):** «No es una bomba» pide permiso de administrador. Ver S5 en `revision-seguridad.md`. Lo demás queda como opción en Ajustes para más adelante.
- **Hoy:** el canal entre la app y el servicio deja leer y escribir a cualquier usuario que haya iniciado sesión. Eso incluye cambiar el modo, desbloquear una bomba («No es una bomba») y cambiar las luces. Las protecciones evitan lo peor, pero en un PC compartido otra cuenta podría cambiar tu configuración.
- **Propuesta:** leer, todos los usuarios. Cambiar cosas, solo los administradores. Como alternativa, se puede dar una opción en Ajustes: «Solo los administradores pueden cambiar ventiladores y luces».

### A4. Permisos de la carpeta de ajustes del servicio · Alta · S
- **Hoy:** `%ProgramData%\Aethervents`, donde están `fans.json` (bombas, curvas, modos) y los ajustes del servicio, hereda los permisos normales de Windows. Un usuario sin privilegios puede crear archivos nuevos en ella, aunque no modificar los que ya creó el servicio. El instalador no puede quitar permisos heredados.
- **Propuesta:** el propio servicio fija los permisos al crear la carpeta: control total para SYSTEM y administradores, y solo lectura para el resto.
- **Por qué:** `fans.json` decide qué canales están protegidos como bomba.

### A5. Auditoría de seguridad: buscar puertas abiertas · Alta · M · **hecha el 18/12/2026, ver [`revision-seguridad.md`](revision-seguridad.md)**
- **Por qué:** el servicio corre como SYSTEM, carga un driver y el actualizador ejecuta programas como administrador. Si alguien encuentra un fallo ahí, puede ejecutar código con todos los permisos. Antes de que lo use mucha gente, hay que revisarlo con calma.
- **Qué se revisa:**
  1. **Actualizador:** huella y firma (A1), que no se pueda desviar la descarga, dónde se guarda el archivo antes de ejecutarlo y que otro usuario no pueda cambiarlo entre la descarga y la ejecución.
  2. **Canal entre la app y el servicio:** permisos (A3), tamaño máximo de cada mensaje, datos mal formados o enormes que tumben el servicio, y qué se puede pedir sin ser administrador.
  3. **Servicio como SYSTEM:** rutas de archivos que dependan del usuario, enlaces simbólicos en `ProgramData`, programas lanzados con rutas sin comillas y permisos de la carpeta de instalación (que nadie sin privilegios pueda cambiar los `.exe` ni las `.dll`).
  4. **OpenRGB:** escucha en `127.0.0.1:6742` y cualquier programa del PC puede hablar con él. Ver qué se puede hacer desde ahí y que Aethervents no se fíe de lo que responda.
  5. **Instalador y desinstalador:** huellas de PawnIO y OpenRGB (ya se comprueban en la CI), carpetas con permisos correctos y que no se pueda aprovechar una actualización para sustituir archivos.
  6. **Archivos de ajustes:** qué pasa si `fans.json` o los ajustes están corruptos o manipulados (valores fuera de rango, bombas desprotegidas) y que «Copiar diagnóstico» no filtre datos personales.
  7. **Dependencias:** buscar paquetes NuGet con fallos conocidos (`dotnet list package --vulnerable` en la CI) y activar Dependabot para que avise de actualizaciones.
  8. **GitHub:** fijar las acciones de la CI a una versión exacta, dar a cada workflow solo los permisos que necesita, activar el análisis de código (CodeQL) y la protección de la rama `main`, y activar el aviso privado de vulnerabilidades. Los ajustes del repositorio los cambias tú.
- **Cómo:** yo leo el código y escribo una lista de hallazgos con su gravedad. Lo grave se arregla con pruebas, en la misma versión. Lo leve se apunta. No tengo `dotnet` aquí, así que lo que necesite ejecutarse lo hace la CI. Nada sustituye a una revisión externa, pero esto cierra lo más evidente.
- **Cuándo:** al empezar la **1.2**, después de la 1.1.1 (que ya trae A1 y A4). Si sale algo grave, se saca una 1.1.2 aparte sin esperar.

---

## B. Seguridad del hardware

### B1. La parte que toca el hardware no tiene pruebas automáticas · Alta · M · **hecho en la 1.3 (ventiladores)**
- **Hecho:** `FanController` habla con el hardware a través de `IFanPort` (en el servicio, `LhmFanPort` con LibreHardwareMonitor). Nuevo proyecto `Aethervents.Service.Tests` con un chip falso: bomba detectada y recordada al reiniciar, a una bomba nunca se le escribe, manual, mínimo del 20 %, calor al 100 %, parado a la BIOS a los 6 s, fallo de escritura a la BIOS, parada del servicio, bomba desbloqueada que vuelve a girar rápido, gráfica AMD que no es bomba, canal sin RPM y modos recuperados. Falta lo mismo para `LightingController`.
- **Hoy:** hay 379 pruebas, todas de la parte común (Core). El servicio no tiene ninguna, y es lo que de verdad escribe en el chip: `FanController` (436 líneas), `HardwareMonitor` y `LightingController`. Las reglas de seguridad sí están probadas, pero no cómo el servicio las aplica a cada canal: descubrir canales, unir grupos, guardar bombas o desbloquear.
- **Propuesta:** separar la parte de LibreHardwareMonitor detrás de una pieza que se pueda simular («chip falso» con canales, RPM y porcentaje). Con ella se prueban casos como: bomba detectada y guardada, canal desbloqueado que vuelve a girar a 4000 RPM, servicio que se para y devuelve todo a la BIOS, o gráfica AMD sin bomba.

### B2. Hardware sin probar sin ninguna marca en la interfaz · Media · S · **hecha en main (1.2, sin publicar), con la plantilla G4**
- **Hoy:** desde la 1.1 se controlan placas de cualquier marca, gráficas AMD y refrigeraciones líquidas por USB, pero nada lo distingue en pantalla del equipo probado. En Iluminación sí aparece «No probado».
- **Propuesta:** etiqueta «No probado» en las tarjetas de ventiladores de chips distintos del de referencia, con un enlace a «Copiar diagnóstico» y una plantilla de GitHub para enviarlo (ver G4).

### B3. Curvas más finas · Media · M · **hecho en la 1.7**
- **Hoy:** cada curva sigue la CPU, la GPU o la más alta de las dos, con una subida y bajada suavizada fija.
- **Propuesta (lo que más piden quienes usan Fan Control):**
  - **Respuesta configurable por curva:** cuánto espera antes de subir o bajar. Así un pico de CPU de dos segundos no acelera los ventiladores.
  - **Más fuentes de temperatura:** el agua de la refrigeración líquida (si la da), la placa o un disco.
  - **Curva mezcla:** el máximo de dos curvas, por ejemplo la de CPU y la de GPU en los ventiladores de la caja.

---

## C. Experiencia de uso

### C1. Primer arranque sin guía · Alta · M · **hecha en main (1.2, sin publicar)**
- **Hoy:** al abrir la app por primera vez, los ventiladores se llaman «Fan #1»…«Fan #7» y no hay ninguna ayuda para saber cuál es cuál. Estaba apuntado desde la Fase 2 y está a medias.
- **Propuesta:** un asistente de tres pasos la primera vez, que se puede saltar:
  1. **Tus ventiladores:** pone cada uno al 100 % unos segundos con «Identificar» y te deja ponerle nombre (Frontal, Trasero, AIO…). Los conectores vacíos se marcan solos.
  2. **Modo general:** Silencioso, Equilibrado o Rendimiento, con una frase de qué hace cada uno.
  3. **Luces:** controlarlas o no, y un modo inicial.

### C2. El tema claro se quedó atrás con el rediseño · Media · S–M
- **Hoy:** el tema claro tiene solo 11 colores definidos. El rediseño añadió brillos y colores fijos pensados para fondo oscuro:
  - El velo de los paneles laterales, `#8C08080A`.
  - El fondo verde de «Protegida», `#1A3FB950`.
  - La etiqueta blanca translúcida de «Activo», `#33FFFFFF`.
  - Las sombras de los brillos.

  En claro pueden verse raros o no verse.
- **Propuesta:** revisar pantalla por pantalla en claro y pasar esos colores fijos a recursos del tema, con su versión clara.

### C3. Accesibilidad · Media · M · **hecha en la 1.9**
- **Hecho:** nombre para el Narrador en todos los controles, marco de foco al usar el teclado (`Focus.Ring`), sensores y componentes de Monitorización como botones, curvas editables con flechas (`CurveKeys`) y paneles que reciben el foco y se cierran con Esc (`ModalFocus`). `AccessibilityTests` recorre todas las pantallas y falla si algo no tiene nombre o foco. **Queda:** probarlo con el Narrador de verdad; la rueda de color solo va con ratón (el código del color se puede escribir).
- **Hoy:** no hay ningún nombre accesible en toda la interfaz. Los botones que solo tienen icono (lápiz, cerrar, recargar) el Narrador los lee sin nombre. Las fichas y tarjetas hechas a medida no siempre muestran dónde está el foco con el teclado.
- **Propuesta:** nombres accesibles en todos los botones de icono, foco visible en fichas, tarjetas y modos, y una prueba completa con el teclado y el Narrador de Windows.

### C4. Nombres de sensores en inglés · Media · M · **punto 1 hecho en main (1.2, sin publicar)**
- **Hoy:** en Monitorización salen los nombres de LibreHardwareMonitor: «Core Average», «GPU Hot Spot», «Memory Available», «Composite Temperature»… El ajuste `Language` existe en `ui.json` pero no se usa.
- **Propuesta:**
  1. Traducir al español los nombres más comunes con una tabla, por ejemplo «Media de núcleos», «Punto más caliente de la GPU» o «Memoria libre». El nombre original sigue en el lápiz, como ahora.
  2. Más adelante, sacar todos los textos de la app a un archivo para ofrecer la app en inglés, ahora que el proyecto es público.

### C5. «Todo en orden» no comprueba nada · Baja · S · **hecha en main (1.2, sin publicar)**
- **Hoy:** la línea bajo los ventiladores del Inicio dice «Todo en orden · N activos» siempre.
- **Propuesta:** que use las mismas reglas que las notificaciones. Si hay un aviso activo (temperatura, ventilador parado, bomba lenta), la línea lo dice en amarillo o rojo.

### C6. Notificaciones configurables · Media · M · **umbrales y «Últimos avisos» hechos en main (1.2, sin publicar); las notificaciones modernas siguen pendientes**
- **Hoy:** los umbrales son fijos: 90 °C en el procesador, 85 °C en la gráfica y 500 RPM en la bomba. Los avisos son los globos antiguos de la bandeja y no queda registro de ellos.
- **Propuesta:**
  - Umbrales ajustables en Ajustes, con los de ahora como valor por defecto.
  - Notificaciones modernas de Windows, que quedan en el centro de notificaciones.
  - Una lista «Últimos avisos» en la app.

### C7. Rediseño de la pestaña Ajustes · Media · M · **hecha en main (1.4, sin publicar)**
- **Hoy:** Ajustes ha ido creciendo opción a opción (arranque, avisos, «Últimos avisos», Actividad, diagnóstico…) y se ve como una lista larga sin orden claro.
- **Hecho:** columna a la izquierda con cinco bloques (General, Avisos, Sensores, Registro y diagnóstico, Acerca de); se ve un bloque cada vez, con su título, icono y frase. Ventiladores e Iluminación no tienen opciones en Ajustes, así que no llevan bloque. «Valores recomendados» pasa a la tarjeta de los avisos y Privacidad a «Acerca de».
- **Propuesta:** ordenarla en bloques con título e icono (General, Avisos, Ventiladores, Iluminación, Registro y diagnóstico, Acerca de), con tarjetas como las del resto de la app, más aire entre opciones y una frase corta bajo cada una. Las opciones y lo que hacen no cambian.

### C8. Iconos en los apartados de Monitorización · Baja · S · **hecha en main (1.4, sin publicar)**
- **Hoy:** los apartados de cada componente («TEMPERATURAS», «USO», «RELOJ»…) solo llevan el texto.
- **Propuesta:** un icono pequeño a la izquierda de cada título, en gris como el texto (como en `capturas/c8-icono-temperaturas.png`: termómetro + «TEMPERATURAS»):
  - Temperaturas → termómetro · Uso → medidor/porcentaje · Reloj → reloj · Potencia → rayo · Voltajes → pila/enchufe · Ventiladores → ventilador · Control de ventiladores → deslizador · Datos → disco · Otros → punto.
  - Mismo estilo de iconos que el resto de la app (Segoe Fluent Icons).

### C9. Rediseño de «Personalizar» en el Inicio · Media · S–M · **hecha en main (1.4, sin publicar)**
- **Hoy:** el panel para elegir qué tarjetas salen en el Inicio es una lista sencilla de casillas.
- **Propuesta:** mostrar cada tarjeta con su icono, nombre y una frase de lo que enseña, un interruptor en lugar de casilla, agrupadas (Cifras grandes, Ventiladores, Memoria y discos, Iluminación), y un botón «Volver a lo de serie». Lo que se guarda no cambia.

---

## D. Datos

### D1. Historial de solo 10 minutos · Media · M–L · **hecho en la 1.3**
- **Hecho:** el servicio guarda cada minuto la media y el pico de temperaturas, ventiladores, cargas y consumos en `%ProgramData%\Aethervents\history` (un archivo por día, unos 2 MB). Se borran los días que pasan de `HistoryRetentionDays` (7). Monitorización tiene rangos de 1 h, 24 h y 7 días (por tramos de 1, 5 y 30 min) y los pide cada 30 s. Código: `MinuteAggregator`, `HistoryStore` (`LongHistory.cs`).
- **Hoy:** el servicio guarda 10 minutos en memoria. Si cierras y abres, o quieres ver qué pasó en la partida de anoche, no hay nada.
- **Propuesta:** guardar en disco un resumen por minuto (mínimo, máximo y media) de los sensores principales durante 7 días. Ocupa poco: unos pocos MB. Las gráficas ganarían rangos de 1 h, 24 h y 7 días.

### D2. Exportar a CSV · Baja · S · **hecho en la 1.3**
- **Hecho:** botón «Exportar» en la gráfica de Monitorización. Separador y decimales del idioma de Windows, con BOM para que Excel lea los acentos. En los rangos largos añade la columna del pico («máx.»). Código: `HistoryCsv`.
- **Propuesta:** un botón «Exportar» en la gráfica de Monitorización que guarda lo que se ve en un archivo que abre Excel.

### D3. Registro de sucesos visible · Media · S–M · **hecho en la 1.3**
- **Hecho:** el servicio apunta en `%ProgramData%\Aethervents\activity.json` (los últimos 100) el arranque, bombas reconocidas y desbloqueadas, avisos de cada canal (por ejemplo, vuelta a la BIOS), calor (100 %), temperaturas perdidas, cambios de modo general y OpenRGB conectado o perdido. Se ve en Ajustes › Avisos › «Actividad» y entra en «Copiar diagnóstico» (los 15 últimos). Código: `ActivityLog`, `ServiceState.LogActivity`, `activity.get`.
- **Hoy:** cuándo se detectó una bomba, cuándo un ventilador volvió a la BIOS o cuándo saltó un aviso solo queda en el registro del servicio, que el usuario no ve.
- **Propuesta:** una lista «Actividad» en Ajustes o en Monitorización con los últimos sucesos, que también se añade a «Copiar diagnóstico».

---

## E. Rendimiento y tamaño

### E1. La app ocupa unos 300 MB instalada y la descarga pesa 96 MB · Media · M · **hecho en la 1.3**
- **Hecho (decisión de José Alejandro: «.NET aparte»):** instalada pasa de **312 MB a 65 MB** (app 3 MB, servicio 13 MB, OpenRGB 48 MB) y el instalador de **97 MB a 23 MB**. El instalador descarga el .NET Desktop Runtime 10 si falta (ver `instalador.md`). Variantes medidas con `tamano.yml`:
  | Variante (sin OpenRGB) | Total | Comprimido |
  | --- | --- | --- |
  | Cada uno con su .NET (hasta la 1.2) | 264 MB | 115 MB |
  | Sin ReadyToRun | 258 MB | 112 MB |
  | Una sola carpeta (6 archivos chocaban) | 184 MB | 78 MB |
  | **.NET aparte (elegida)** | **16 MB** | **7 MB** |
- **Windows Forms (25 MB):** con .NET aparte ya no va dentro de Aethervents, así que cambiar el icono de la bandeja no ahorraría espacio. Se deja como está.
- **Hoy:** una app parecida de luces y ventiladores ronda los 100 MB. La nuestra, instalada, unos 300 MB. Todavía **no está medido** qué pesa cada parte; estas son las sospechas, de más a menos probable:
  1. **Dos copias completas de .NET.** La app y el servicio se publican por separado y cada uno lleva su propio .NET dentro (`self-contained`). La de la app incluye además WPF, que es la parte grande.
  2. **ReadyToRun activado** en app y servicio: el arranque es más rápido, pero cada `.dll` pesa casi el doble.
  3. **Sin recorte** de lo que no se usa. WPF no admite bien el recorte automático, así que no es una solución fácil.
  4. **OpenRGB dentro:** su propia carpeta con programa, bibliotecas y complementos que quizá no hacen falta.
  5. **Ficheros sueltos:** idiomas extra de las bibliotecas, símbolos de depuración (`.pdb`) y archivos de LibreHardwareMonitor que no se usan.
- **Medido (18/12/2026, paso «Medir tamaño» de la CI):** total instalado **312 MB**; instalador **97 MB**.
  | Parte | Tamaño |
  | --- | --- |
  | App (`Aplicacion`) | 174 MB |
  | Servicio | 90 MB |
  | OpenRGB | 48 MB |

  Lo más llamativo: las dos copias de .NET se repiten archivo por archivo (`System.Private.CoreLib.dll` 15 MB ×2, `System.Private.Xml.dll` 7 MB ×2, `coreclr.dll` ×2…). La app lleva **Windows Forms** entero (`System.Windows.Forms*.dll`, más de 22 MB), seguramente solo por el icono de la bandeja. OpenRGB trae `dxcompiler.dll` (12 MB), que probablemente no hace falta. Los `.pdb` solo son 0,6 MB: no merece la pena.
- **Plan:**
  1. **Medir primero.** Hecho en la 1.1.1: cada compilación deja la tabla en el resumen de Actions. La CI escribe una lista con el peso de cada carpeta y cada archivo grande, para ver dónde está el peso en vez de adivinar.
  2. **Quitar lo que sobra** sin riesgo: `.pdb`, idiomas, complementos de OpenRGB sin uso.
  3. **Compartir una sola copia de .NET** entre app y servicio, o instalar el runtime de .NET aparte desde el instalador (ocupa menos, pero hay que instalarlo y mantenerlo al día).
  4. **Probar sin ReadyToRun** y medir cuánto se gana y cuánto se tarda más en abrir.
  5. Elegir con datos: una combinación que baje claramente de los 300 MB sin que la app arranque más lento ni se rompa.
- **Ojo:** el instalador con .NET aparte baja mucho el tamaño, pero añade una descarga y un posible fallo en equipos sin él. Se decide con los números delante.
- **Meta:** instalada, lo más cerca posible de los 100 MB; descarga y actualizaciones bastante por debajo de los 96 MB actuales. Los recursos en uso (RAM) ya cumplen: unos 30 MB con la ventana cerrada.

### E2. La vigilancia de avisos pide todos los sensores cada 10 s · Baja · S · **hecho en la 1.8**: pregunta nueva `watch.get`, unos cientos de bytes. Falta medir la app en la bandeja en su equipo.
- **Hoy:** desde la bandeja, para revisar cuatro cosas, la app pide la lectura completa de sensores y el estado de los ventiladores.
- **Propuesta:** una pregunta ligera nueva al servicio, «estado de avisos», que devuelva solo lo necesario. Hay que medir antes y después el consumo de la app en la bandeja, que eran 4,6 MB.

### E3. Medir el arranque con los datos nuevos · Alta · S (lo haces tú)
- La 1.1 apunta en «Copiar diagnóstico» cuánto tarda en encontrar el hardware. Con tus números se decide si hace falta más.

---

## F. Mantenimiento del código

### F1. Pantallas con demasiado código en un solo archivo · Media · M
- **Hoy:** la lógica de Ventiladores tiene 1147 líneas, la de Monitorización 917 y la del Inicio 762. Cuanto más grande, más fácil que un cambio rompa otra cosa sin que se note.
- **Propuesta:** dividir cada una por partes (tarjeta de ventilador, curvas, panel de edición…) y sacar a la parte común las reglas que se puedan probar, como ya se hizo con «Sin ventilador» o el eje de las gráficas.
- **Hecho en la 1.3:** cada pantalla repartida en archivos de una sola función (Ventiladores: tarjeta, curvas, servicio; Monitorización: fila de sensor, gráfica, Resumen; Inicio: cifras, iluminación, ventiladores y discos). Ningún archivo pasa de 450 líneas. El código es el mismo, solo cambia de sitio.

### F2. La CI usa piezas que GitHub va a retirar · Alta · S
- **Hoy:** cada compilación avisa de que `actions/checkout@v4` y `actions/setup-dotnet@v4` usan Node 20, que GitHub está retirando. Hay un flujo antiguo de la Fase 0 (`phase0-sensorprobe.yml`) que ya no se usa.
- **Propuesta:** subir a las versiones nuevas de esas acciones y borrar el flujo de la Fase 0.

### F3. Publicar una versión es manual y propenso a errores · Media · S
- **Hoy:** para cada versión hay que subir el número a mano, crear la etiqueta en la web y arrastrar los archivos. Así salió la etiqueta `v.1.0.0` con un punto de más.
- **Propuesta:** un botón en GitHub (Actions > «Publicar versión», que pulsas tú) que pide el número, crea la etiqueta bien escrita, compila, adjunta instalador y zip, y escribe las notas en español a partir de los cambios.

---

## G. Proyecto público

### G1. README sin capturas ni guía de descarga · Media · S
- **Propuesta:**
  - Capturas del rediseño.
  - Un botón de descarga a la última versión.
  - Requisitos: Windows 11 y PawnIO.
  - Preguntas frecuentes: SmartScreen, anticheats, qué hace el servicio, cómo desinstalar.
  - Un resumen en inglés para quien llegue de fuera.

### G2. Licencias en cada versión · Media · S · **hecha en la 1.9**: `installers/notas-licencias.md` va en las notas de cada versión
- **Hoy:** `THIRD-PARTY-NOTICES.md` lo explica, pero las Releases no lo dicen.
- **Propuesta:** que las notas de cada versión enlacen el código fuente exacto de OpenRGB 1.1 (GPL-2.0) y de PawnIO 2.2.0, porque van dentro del instalador.

### G3. Instalar con winget · Baja · S–M
- **Propuesta:** publicar en winget para que se pueda instalar con `winget install Aethervents`. Mejor después de la firma (A2).

### G4. Plantilla «Mi hardware» para issues · Baja · S · **hecha (`.github/ISSUE_TEMPLATE/mi-hardware.yml`)**
- **Propuesta:** una plantilla de GitHub que pida pegar «Copiar diagnóstico» y decir qué funciona y qué no. Sirve para ampliar la compatibilidad con equipos de otras personas.

---

## H. Iluminación

### H1. Un color por zona · Baja · M
- **Hoy:** cada dispositivo tiene un solo color, aunque la placa tiene 4 zonas.
- **Propuesta:** elegir un color o un modo distinto por zona en el panel del dispositivo.

### H2. Las luces avisan · Baja · S · **hecho en la 1.7**, en Ajustes › Avisos, apagado de serie (`LightingAlert`)
- **Propuesta:** aprovechar las notificaciones. Si salta un aviso de temperatura o de bomba, las luces parpadean en rojo hasta que se resuelve, como opción en Ajustes.

### H3. OpenRGB siempre listo · Media · S–M · **hecho en la 1.7**: se vigila cada 30 s; 3 intentos como mucho hasta que conecte (`OpenRgbKeeper`)
- **Hoy:** las luces dependen de que OpenRGB esté abierto con su servidor. La app lo abre al arrancar, pero si se cierra después no se vuelve a abrir solo hasta que entras en Iluminación.
- **Propuesta:** que la app de la bandeja vigile que OpenRGB siga abierto, que lo arranque minimizado y que reconecte sola.

### H4. Editor avanzado de luces, como el de OpenRGB · Media · L
- **Hoy:** Aethervents solo deja elegir un modo, un color y un brillo por dispositivo. OpenRGB, que usamos por debajo, deja mucho más: elegir cada LED, pintarlos de uno en uno, y ver el dispositivo dibujado. Detalle en el apartado **I6**.
- **Propuesta:** un editor avanzado opcional, para quien quiera más control. Lo normal sigue igual de sencillo.

---

### H5. Fallo: el modo de un dispositivo se pierde al cambiar de pantalla · Alta · S · **hecho en la 1.3**
- **Causa:** al abrirse, Iluminación guardaba sus ajustes de fábrica (sin modos propios, con el color y los tramos por defecto) antes de recibir los del servicio. Pasaba cada vez que se entraba en la pantalla. **Arreglo:** `LoadedGate`: no se guarda nada hasta tener los ajustes del servicio.
- **Visto el 18/12/2026, en la 1.2.0 (vídeo de José Alejandro):**
  1. Todo está en «Temperatura» desde «Todos a la vez».
  2. En la gráfica (RTX 3070), con el lápiz, se elige «Apagada» y se cierra el panel.
  3. La lista muestra la gráfica como «Apagada» y «Todos a la vez» ya no marca ningún modo. Hasta aquí, bien.
  4. Se va a Monitorización y se vuelve a Iluminación. La pantalla sale vacía un momento («Aparecerán al conectar con OpenRGB») y luego **la gráfica vuelve a estar en «Temperatura»** y «Todos a la vez» vuelve a marcar «Temperatura · Activo».
- **Qué debería pasar:** la gráfica sigue «Apagada». El modo de cada dispositivo se guarda y no lo pisa el modo general.
- **Por dónde mirar:** si el ajuste propio del dispositivo llega al servicio y se guarda (`LightingSettings`, ajustes por dispositivo frente a `Mode` general y `SetAllMode`), y si al volver a abrir Iluminación la pantalla vuelve a aplicar el modo general a todos (`LightingViewModel`, `RefreshAllModes`/`OnAllModeChosen`: comprobar que marcar el modo al cargar no dispara la orden «Todos a la vez»).
- **Falta saber:** si la luz de la gráfica se volvió a encender de verdad o solo cambió el texto en la app.
- **Prueba que hay que añadir:** elegir un modo propio en un dispositivo, recargar los ajustes y comprobar que se conserva.

### H6. «Exportar» casi no se ve en Monitorización · Baja · S · **hecho en main (1.4)**
- **Visto el 18/12/2026 (captura en `capturas/h6-exportar-poco-visible.png`):** en la gráfica de Monitorización, a la izquierda de los botones 1 min · 5 min · 10 min · 1 h · 24 h · 7 días, la palabra «Exportar» sale en gris muy oscuro sobre el fondo oscuro. Casi no se lee y no parece un botón.
- **Causa probable:** el estilo `Button.Link` (en `Controls.xaml`) no da color al texto, así que «Exportar» se queda con el color por defecto del botón en lugar del color de texto del tema. Pasa en el tema oscuro; habrá que mirar también el claro.
- **Qué debería pasar:** «Exportar» se lee bien en los dos temas, con el color de texto del tema o el de acento, y se nota que se puede pulsar (por ejemplo, con un icono de descarga a su izquierda, como los otros botones de la app).
- **Por dónde mirar:** el color del texto en `Button.Link`; mirar si otros botones con ese estilo tienen el mismo fallo; `MonitoringView.xaml` (botón «Exportar», línea del `ExportCommand`).
- **Hecho:** `Button.Link` usa el color de texto secundario del tema (más claro al pasar el ratón). «Exportar» lleva un icono de descarga. Arregla también «Saltar la guía» del primer arranque, que tenía el mismo fallo.

### H7. Fallo: «Control de ventiladores» enseña ventiladores que no existen · Media · S · **hecho en main (1.5)**
- **Visto el 20/12/2026, en la 1.4.0 (captura y vídeo de José Alejandro).** En Monitorización, en la placa base, el bloque «Control de ventiladores» lista siete controles:
  - «Fan #7 (control)» marca **100 %** y José Alejandro dice que ese ventilador no existe (en «Ventiladores» marca 0 RPM).
  - «Fan #1 (control)» y «Fan #4 (control)» marcan **30 %** y tampoco tienen ventilador conectado (0 RPM).
  - Los que sí giran (Fan #2, AIO, Caja, Fan #6) marcan 24–29 %.
- **Qué debería pasar:** solo se enseña el control de un ventilador que existe. Si el sensor del chip no se corresponde con nada conectado, no sale (o sale marcado como «sin ventilador») y no enseña un 100 % que asusta.
- **Causa probable:** la placa (chip Super I/O) tiene siete canales de control y la app los enseña todos, aunque en seis de ellos no haya nada enchufado. El valor de un canal sin ventilador es lo que deje la BIOS (30 %, 100 %…). No es un valor real.
- **Por dónde mirar:** cómo se crean las filas de «Control de ventiladores» en la lista de sensores (`SensorKind.Control`, `MonitoringViewModel`/`MonitoringItems`); ocultar el control cuando su ventilador de pareja marca 0 RPM de forma constante (con cuidado: un ventilador parado por fallo **sí** hay que enseñarlo, mirar la regla de «ventilador parado» de Ventiladores); mirar si la pestaña Ventiladores también cuenta Fan #1, #4 y #7.
- **Cuidado con la seguridad:** no cambia nada de lo que se manda a los ventiladores. Solo cambia lo que se enseña. Las protecciones siguen igual.
- **Hecho:** `FanPresence` (Core): un ventilador «existe» si no se ha visto aún o si ha girado alguna vez; el control de uno que solo ha marcado 0 RPM se oculta (sigue en «Mostrar ocultos» y lo que el usuario fuerce se respeta). Un ventilador que giraba y se para sigue enseñando su control.
- **Prueba que hay que añadir:** con una lista de sensores donde un control no tiene ventilador con RPM, ese control no sale en Monitorización (o sale marcado). Un ventilador parado que antes giraba sigue saliendo.

### H8. Fallo: la gráfica de Monitorización se reinicia al cambiar de pantalla · Alta · S · **hecho en main (1.5)**
- **Visto el 20/12/2026, en la 1.4.0 (vídeo de José Alejandro).** Se marcan varios valores para verlos en la gráfica de abajo (varias temperaturas del procesador, de la gráfica y de la placa). Se va a Iluminación y se vuelve a Monitorización, y **la selección se ha perdido**: la gráfica ha vuelto a como estaba al abrir la app y hay que marcar todo otra vez.
- **Qué debería pasar:** al volver a Monitorización quedan marcados los mismos valores y el mismo rango (1 min, 5 min…) que se habían elegido. Mejor aún: que se conserve al cerrar y abrir la app.
- **Causa probable:** como pasaba en H5 con Iluminación, la pantalla se crea de nuevo cada vez que se entra y empieza desde cero. La lista de valores marcados para la gráfica vive solo dentro de esa pantalla.
- **Por dónde mirar:** `MonitoringViewModel` y `MonitoringViewModel.Chart.cs` (lista de series elegidas y rango); cómo crea `MainViewModel` cada pantalla (si crea una nueva al navegar o conserva la misma). Dos caminos: conservar el modelo de la pantalla mientras la app está abierta, o guardar la selección en los ajustes (con una clave estable de sensor, no el nombre).
- **Falta decidir:** si basta con que se conserve mientras la app está abierta, o si quieres que también al cerrarla.
- **Prueba que hay que añadir:** elegir dos sensores para la gráfica, crear de nuevo la pantalla (como al navegar) y comprobar que siguen elegidos.
- **Hecho:** `ChartSelectionMemory` (Core) recuerda sensores y rango mientras la app está abierta; `MonitoringViewModel` lo guarda al elegir, quitar o cambiar de rango, y lo recupera con la primera lectura. Quitar todo también se recuerda (no vuelven los de serie). Al cerrar la app se pierde (decidido: basta con esto).

### H9. «Velocidad del bus» del procesador siempre marca 100 MHz · Baja · S · **hecho en main (1.5)**
- **Visto el 20/12/2026, en la 1.4.0 (José Alejandro):** en Monitorización, procesador, «Velocidad del bus» marca siempre 100 MHz y nunca sube ni baja.
- **Lo que he mirado:** la app no calcula ese valor. Solo traduce el nombre («Bus Speed» → «Velocidad del bus», `SensorNames.cs`) y enseña lo que da LibreHardwareMonitor.
- **Causa probable (sin confirmar):** no es un fallo. En un Intel de 12.ª generación (i5-12600KF) el reloj base (BCLK) se queda fijo en 100 MHz. Lo que sube y baja son los multiplicadores de cada núcleo, y eso ya se ve en «Núcleos #1…», que sí cambian. Solo se movería si se hiciera overclock del BCLK.
- **Hecho:** `ClockFormat`: las frecuencias por debajo de 1000 MHz enseñan un decimal si lo hay (99,8), por encima enteros. Si LibreHardwareMonitor da 100,0 exacto seguirá saliendo «100»: entonces es lo que da el sensor.
- **Qué hacer (antes):** comprobarlo en la 1.5 comparando con HWiNFO o CPU-Z (si también marcan 100 MHz fijo, es correcto). Si es correcto, dejar la fila pero con una explicación («Reloj base: fijo, es normal»), o ocultarla por defecto para que no parezca un sensor roto.
- **Comparado con CPU-Z (captura del 20/12/2026, `ROG CPU-Z 3.02.1`):** «Bus Speed» = **99,76 MHz**, con el núcleo #0 a 4688 MHz (multiplicador x47). Es decir, el bus **sí es ~100 MHz** y casi no se mueve (varía décimas, no más). La app marca 100 exacto: o redondea o el sensor no refleja esas décimas.
- **Conclusión:** no es un fallo grave. Queda por mirar solo si la app podría enseñar los decimales (99,76) en vez de 100 fijo. Si el sensor de LibreHardwareMonitor ya da 100,0 exacto, no hay nada que hacer salvo la nota «fijo, es normal».
- **Dato útil de la misma captura:** el chip de la placa es un Nuvoton NCT6798D-R (hasta 7 ventiladores), lo que encaja con los siete canales de H7.

### R1. Revisión general de la app (22/12/2026) · Alta · M · **hecho, publicado en la 1.6**
Servicio:
- **Seguridad:** si el hardware dejaba de leerse, los ventiladores seguían para siempre la última temperatura. Ahora, pasado el intervalo más 10 s, cuenta como no tenerla y vuelven a la BIOS (`FanController.Tick`).
- **Seguridad:** perder la lectura de la CPU o la GPU en pleno calor quitaba la protección del 100 %. Ahora solo la quita un valor bajo de verdad (`ThermalGuard`).
- Si fallaba un componente (un disco) se perdía la lectura entera. Ahora solo se queda sin valores él.
- Si una lectura tardaba más que el intervalo, no se atendían las órdenes de ventiladores ni había pausa entre lecturas.
- Un programa que se desconectaba del canal en mal momento paraba el servicio entero (`PipeServer`).
- **Memoria:** LibreHardwareMonitor guardaba 24 h de valores de cada sensor que no se usaban (`ValuesTimeWindow`).
- Pedir una gráfica larga (24 h, 7 días) bloqueaba el hilo que controla los ventiladores.
- Luces animadas: la temperatura y el estado se recalculaban 25 veces por segundo.
- Historial: un archivo ocupado podía borrarse; un fallo de escritura perdía sensores el resto del día; atrasar el reloj dejaba de guardar.
- Ajustes: se escriben hasta el disco antes de reemplazar el archivo y se reintenta la lectura si está ocupado.

App:
- La gráfica no dibujaba a partir del noveno sensor. Ahora se piden por partes (`HistoryMerge`).
- Una respuesta lenta podía pintar en la gráfica el rango anterior o una selección ya quitada.
- H7 ocultaba el control de la gráfica si sus ventiladores estaban parados en reposo. Ahora solo mira los de la placa y el máximo desde que arrancó el servicio.
- Al cerrar a la bandeja, la última pantalla seguía en memoria; y con la guía abierta seguía preguntando al servicio.
- Tema y color sin «Guardar» se quedaban puestos hasta reiniciar. Ahora vuelven a lo guardado al salir de Ajustes.
- Actualizador: una descarga cortada se quedaba esperando siempre, y cada actualización dejaba 23 MB en la carpeta temporal.
- El Inicio redibujaba ventiladores, memoria y discos en cada lectura aunque no cambiaran. Buscar programas en conflicto se hace fuera del hilo de la interfaz.
- Interruptor «Animaciones» quitado: no hacía nada.
- Errores no controlados en `%AppData%\Aethervents\errores.log`.

### M. Mejoras elegidas el 22/12/2026
- **M1. Modos por programa** (cambiar de curva al abrir un juego): **descartado** por José Alejandro. No proponerlo otra vez.
- **M2. Copia de tus ajustes**: **hecho en la 1.8**. Ajustes › General › «Guardar copia» y «Recuperar». Lleva curvas, modos, luces, nombres y apariencia. No lleva qué ventilador es la bomba (lo decide cada equipo) ni la ruta de OpenRGB (la app abre ese programa). Antes de recuperar guarda lo que hay en `%AppData%\Aethervents\ajustes-anteriores.json`.
- **M3. Temperaturas en el icono de la bandeja** al pasar el ratón: **hecho en la 1.8**. Procesador, gráfica y bomba.
- **M4. Ordenar la pestaña Curvas**: **hecho en la 1.7**. A la vista: nombre, temperatura y gráfica. En «Avanzado», plegado y con un resumen: respuesta y simulación.
- **M5. Deshacer al borrar** una curva o una combinación de colores (8 segundos): **hecho en la 1.7**. La curva vuelve con los ventiladores que la seguían.
- **M6. Repasar el tema claro y la ventana pequeña:** **hecho en la 1.9**. En 900 px, Ajustes cortaba los botones e interruptores (ahora los bloques van arriba, en fila), «Personalizar» partía las palabras y «Reacciona a» no cabía. En la guía, los pasos hechos salían con un cuadro en vez de la marca. `LayoutTests` avisa si algo se vuelve a cortar.
- **M7. Medir RAM y CPU** con su «Copiar diagnóstico» antes de optimizar más.

### H10–H12. Fallos vistos el 22/12/2026 probando la 1.7 · **hecho en la 1.7**
- **H10. Modo general vacío** al borrar una curva: el desplegable perdía su línea al cambiar la lista. Ahora se quita la selección, se cambia la lista y se vuelve a poner.
- **H11. Ninguna pestaña marcada** al entrar en Ventiladores: los botones de la pantalla anterior y la nueva compartían nombre de grupo (`GroupName`) y se desmarcaban entre sí. **No poner `GroupName` en las pantallas**: el modelo ya desmarca los demás. También podía pasar en Monitorización, Inicio y Ajustes.
- **H12. Mezcla rediseñada:** tarjetas con miniatura, gráfica con todas las curvas y su punto de ahora, y «Ahora iría al X %» con la que manda.

### H13. Ventilador atascado al encender el PC · **hecho en la 1.8** (confirmado por José Alejandro el 25/12/2026)
Visto el 25/12/2026: el AIO se quedaba en 60 % con «bajando al 24 %» hasta cambiar de modo. LibreHardwareMonitor pierde la orden si el chip está ocupado y no repite un valor que cree ya escrito. `ControlWriter` lo reescribe de verdad cada 5 s hasta que el chip obedece. **Queda por mirar:** si se pierde la orden de devolver un canal a la BIOS, no se repite.
- **Pruebas de pantalla** (`tests/UnitTests/Aethervents.UI.Tests`): abren las vistas de verdad en GitHub. Con la variable `AETHERVENTS_CAPTURAS` guardan fotos en esa carpeta: sirven para revisar el diseño sin tener el PC delante.

## Orden propuesto

| Versión | Qué | Por qué primero |
|---|---|---|
| **1.1.1** (arreglos rápidos, **hecha en main, sin publicar**) | A1 huella del actualizador · A4 permisos de la carpeta · F2 CI al día · C2 tema claro · F3 botón «Publicar versión» | Seguridad y cosas pequeñas que ya pueden fallar |
| **1.2** (uso diario) | **A5 auditoría de seguridad (primero)** · C1 asistente de primer arranque · C4 sensores en español · C5 «Todo en orden» real · C6 avisos configurables · B2 «No probado» · G1 README | Lo que nota quien instala la app por primera vez |
| **1.3** (datos y solidez) | H5 arreglar el modo de cada dispositivo en Iluminación · D1 historial de 7 días · D2 CSV · D3 actividad · B1 pruebas del servicio · F1 dividir pantallas · E1 descarga más pequeña | Más información y menos riesgo al seguir creciendo |
| **1.4** (luces avanzadas y diseño) | C7 rediseño de Ajustes · C8 iconos en los apartados de Monitorización · C9 rediseño de «Personalizar» el Inicio · H6 «Exportar» poco visible · I5 luces por zona · H4/I6 editor avanzado por LED | Primero lo de diseño (corto y visible); luego la base de las zonas y el editor completo encima |
| **1.5** (arreglos de Monitorización) | H8 la gráfica no se reinicia al cambiar de pantalla · H7 no enseñar controles de ventiladores que no existen · H9 revisar «Velocidad del bus» | Fallos vistos con la 1.4.0; son pequeños y se notan a diario |
| **1.6** | R1 revisión general | Seguridad y fallos encontrados al repasar todo el código |
| **1.7** (ventiladores y luces) | B3 curvas más finas · H2 las luces avisan · H3 OpenRGB siempre listo · I6 combinaciones por LED | Lo que más se usa cada día |
| **1.8** (tus ajustes y la bandeja) | M2 copia de tus ajustes · M3 temperaturas en el icono de la bandeja · E2 menos trabajo en la bandeja | Elegido por José Alejandro el 22/12/2026 |
| **1.9** (acabado, **publicada**) | C3 accesibilidad · G2 licencias · M6 repaso del tema claro y la ventana pequeña. E3 (arranque) queda pendiente de su «Copiar diagnóstico» | Pulir lo que ya hay |
| **Más adelante** | A2 firma y G3 winget (cuando SignPath responda) · A3 permisos por usuario | Dependen de terceros o son de mejora fina. Firma, winget, accesibilidad, curvas y luces por zona están detallados en el apartado **I** |

**Lo que necesito de ti antes de empezar cualquiera:**
- Elegir qué versión o qué puntos hacer.
- Pedir la firma a SignPath (A2), si la quieres.
- Pasarme el «Copiar diagnóstico» con los tiempos de arranque (E3).

---

## I. «Más adelante», en detalle

Planteamiento completo de los cinco puntos que dependen de terceros o son de mejora fina. Sigue sin haber código.

### I1. Firma del instalador con SignPath Foundation (amplía A2)

**Objetivo:** que Windows muestre un editor conocido en vez de «Editor desconocido», que el actualizador pueda comprobar la firma (A1) y poder publicar en winget sin problemas (I2).

**Requisitos de SignPath y cómo está Aethervents**

| Requisito | Estado |
|---|---|
| Licencia de código abierto aprobada por la OSI | ✔ GPL-3.0 |
| Código en un repositorio público | ✔ desde el 15/12/2026 |
| Sin componentes cerrados | ✔ LibreHardwareMonitor (MPL-2.0), OpenRGB (GPL-2.0) y PawnIO (GPL con excepción) son abiertos. Hay que revisarlo de nuevo antes de pedirlo |
| Compilación automática | ✔ GitHub Actions |
| Página de descarga que explique qué hace | ✘ falta el README de G1 |
| Verificación en dos pasos en GitHub y en SignPath para todos los del equipo | Lo activas tú (solo estás tú) |
| Política de firma publicada en el repositorio | ✘ falta un `CODE_SIGNING.md`: qué se firma, quién aprueba y cómo se compila |

**Pasos**
1. **Preparar el repositorio (yo):** README con descarga y explicación (G1), `CODE_SIGNING.md` y comprobación de licencias.
2. **Solicitud (tú):** en signpath.org/apply, con tu cuenta y la verificación en dos pasos activada.
3. **Esperar la respuesta.** No depende de nosotros.
4. **Conectar (tú y yo):** instalas la app de SignPath en el repositorio de GitHub y yo preparo la configuración. Qué se firma: `Aethervents.exe`, `Aethervents.Service.exe` y el instalador.
5. **CI en dos pasadas (yo):**
   1. Compilar.
   2. Mandar a firmar la app y el servicio.
   3. Construir el instalador con esos archivos ya firmados.
   4. Mandar a firmar el instalador.
   5. Publicar.

   SignPath solo firma lo que sale de la CI del repositorio público, no archivos subidos a mano.
6. **Aprobación (tú):** cada versión puede pedir que la apruebes en SignPath con un clic antes de firmarse.
7. **Actualizador (yo):** antes de ejecutar el instalador descargado, comprueba que está firmado y que el editor es el esperado (completa A1).

**Cosas a saber**
- El editor que aparece en Windows será «SignPath Foundation», no tu nombre.
- La firma no quita SmartScreen al momento. La reputación se gana con descargas, aunque el aviso pasa de «editor desconocido» a uno con editor.
- **Si lo rechazan:** se puede comprar un certificado propio de firma de código, que es de pago y lleva tu nombre como editor. El resto del plan sirve igual.

### I2. Instalar con winget (amplía G3)

**Objetivo:** que se pueda instalar y actualizar con `winget install Aethervents` y `winget upgrade`.

**Lo que ya cumple Aethervents:** el instalador funciona en silencio (Inno Setup), se descarga de una dirección fija de GitHub Releases y no necesita nada más instalado.

**Pasos**
1. **Esperar a la firma (I1).** Los paquetes nuevos pasan una validación automática y un análisis antivirus. Un instalador sin firmar que además instala un servicio y un driver tiene más papeletas de que lo frenen.
2. **Preparar el manifiesto (yo):** son los archivos de texto que describen el paquete:
   - **Identificador:** por ejemplo `AlexCorrea.Aethervents`. Hay que elegirlo y ya no se cambia.
   - **Tipo de instalador:** Inno.
   - **Instalación para todo el equipo:** pide administrador.
   - **Descripción** en español y en inglés.
   - **Licencia GPL-3.0** y enlaces.
3. **Probarlo (tú, con mi guía):** en el Windows Sandbox con el script del repositorio de winget.
4. **Enviarlo (tú):** se manda como propuesta al repositorio `microsoft/winget-pkgs` con la herramienta oficial `wingetcreate`. Lo revisan automáticamente y a veces una persona.
5. **Versiones siguientes (yo):** la CI manda solo la versión nueva a winget con `wingetcreate update` cuando publicas una Release. Para eso necesita un token de tu cuenta de GitHub guardado como secreto del repositorio, que creas tú.

**Cosas a saber:** winget y el botón «Buscar actualizaciones» conviven bien, porque los dos usan el mismo instalador. Quien instale con winget también puede actualizar desde la app.

### I3. Accesibilidad (amplía C3)

**Lo que hay hoy (revisado en el código)**
- **Ningún nombre accesible** en toda la interfaz. El Narrador lee los botones de solo icono (lápiz, cerrar, recargar, subir/bajar, papelera) como «botón», sin decir qué hacen.
- **Foco invisible en 10 estilos.** Las fichas, los modos, los segmentos y las tarjetas lo tienen quitado, así que con la tecla Tab no se ve dónde estás.
- **La gráfica de curvas solo se edita con el ratón.** No responde a ninguna tecla.
- **Los controles dibujados a mano no informan de su valor:** anillos de porcentaje, líneas, gráficas y la barra de temperaturas de luces.
- **Información que solo se da por color:** el punto verde, amarillo o rojo de la temperatura y el verde de «Protegida». Quien no distingue colores se lo pierde.
- **No se adapta al contraste alto de Windows.** Usa siempre sus propios colores.
- **98 tamaños de letra fijos** en las pantallas. No siguen el «Tamaño del texto» de Windows.

**Propuesta, por orden**
1. **Nombres:** nombre accesible en cada botón de icono y en cada interruptor, por ejemplo «Editar ventilador Caja» o «Controlar la placa ASUS».
2. **Teclado:**
   - Volver a mostrar el foco con un borde del color de acento.
   - Revisar el orden de Tab en cada pantalla.
   - Escape cierra los paneles laterales.
   - Atajos Ctrl+1…5 para ir a cada sección.
3. **Curvas con teclado:** Tab elige un punto, las flechas lo mueven (izquierda y derecha, temperatura; arriba y abajo, porcentaje), Supr lo borra e Insert añade uno. Cada movimiento se anuncia («Punto 3: 60 °C, 55 %»).
4. **Valores de los controles dibujados:** cada anillo, línea y gráfica dice su valor al Narrador, por ejemplo «Caja, 31 %, 613 RPM» o «Procesador 24 °C, máximo 38».
5. **No solo color:** el punto de temperatura lleva también un texto («normal», «alta», «muy alta») para el Narrador y en la etiqueta del ratón. «Protegida» ya lleva el candado.
6. **Avisos hablados:** los avisos de la parte de arriba («Servicio no disponible», «Buscando el hardware…») se anuncian solos cuando cambian.
7. **Contraste alto:** si Windows lo tiene activado, la app usa los colores del sistema.
8. **Tamaño del texto:** que la app siga el «Tamaño del texto» de Windows.
9. **Prueba:** recorrido completo con el Narrador y solo teclado, y una pasada con Accessibility Insights (la herramienta gratuita de Microsoft).

**Esfuerzo:** pasos 1, 2, 5 y 6, unos días. Pasos 3, 4, 7 y 8, otros tantos.

### I4. Curvas más finas (amplía B3) · **hecho en la 1.7**

**Hecho:** por cada curva propia, «Al subir» (al momento, 3 s, 10 s; con 80 °C o más nunca se espera), «Al bajar» (rápido, normal, lento) y «Margen para bajar» (0, 2, 5, 8 °C). Fuentes nuevas: «Discos» (el más caliente) y «Un sensor» (cualquier temperatura: agua, placa…). Si la fuente deja de llegar, se usa la más alta entre CPU y GPU y sale un aviso en el ventilador. «Nueva mezcla» junta 2 o 3 curvas y usa la velocidad más alta. «Simular temperatura» bajo la gráfica. De serie todo sigue como antes. Código: `CurveFollower.cs`. La mezcla por media no se ha hecho: el máximo es lo seguro.

**Lo que hay hoy:** cada curva sigue la CPU, la GPU o la más alta de las dos (o «Auto»). La velocidad sube al momento y baja como mucho un 3 % por ciclo. Un pico de CPU de dos segundos, como al abrir un programa, sube los ventiladores de golpe.

**Propuesta (las cuatro partes son independientes)**

1. **Respuesta configurable por curva.** En el editor de cada curva, dos desplegables:
   - **Al subir:** «Al momento» (como ahora), «Tras 3 s», «Tras 10 s». Usa la media de los últimos segundos, así un pico corto no la sube.
   - **Al bajar:** «Rápido», «Normal» (como ahora) o «Lento».
   - **Margen («histéresis»):** no bajar hasta que la temperatura caiga 2, 5 u 8 °C por debajo de donde subió. Evita el sube y baja constante.
   - Por defecto todo queda como ahora, así que nadie nota un cambio que no haya pedido.

2. **Más fuentes de temperatura,** además de CPU, GPU y la más alta:
   - **Agua de la refrigeración líquida:** si la da, como las de USB que ya se leen desde la 1.1. Es la fuente más estable para los ventiladores del radiador.
   - **Placa:** sus sondas, como «Temperature #1».
   - **El disco más caliente:** útil para un ventilador frontal sobre los discos.
   - **«Elegir un sensor…»:** cualquier temperatura de Monitorización.
   - **Seguridad:** si la fuente deja de leerse, la curva usa la más alta entre CPU y GPU y avisa. Si tampoco hay CPU, se vuelve a la BIOS, como ahora.

3. **Curva mezcla:** un tipo de curva nuevo que toma el máximo (o la media) de dos o tres curvas que ya tengas. Por ejemplo, «el mayor entre la curva de CPU y la de GPU» para los ventiladores de la caja.

4. **Probar sin esperar:** en el editor, un deslizador «Simular temperatura» que muestra qué porcentaje daría cada ventilador con esa curva, sin tocar nada de verdad.

**Lo que no cambia:** los mínimos de seguridad, las bombas nunca se controlan, la vuelta a la BIOS sin sensores y el control térmico de emergencia.

**Pruebas:** todas las reglas nuevas (media de segundos, margen, mezcla, fuente perdida) van en la parte común y se pueden probar sin hardware, primero en rojo.

### I5. Luces por zona (amplía H1) · **hecha en main (1.4, sin publicar)**

**Hecho:** apartado «Zonas» en el panel del dispositivo (sale con 2 o más zonas con LED). «Igual en todas las zonas» encendido = como antes. Cada zona tiene un interruptor «Propio»; al encenderlo empieza como el dispositivo y se edita con el mismo editor (solo Apagada, Estático, Respiración y Temperatura), con un aviso arriba y «Volver al dispositivo». Vista previa con un trozo por zona. El servicio manda un solo paquete con el color de cada LED. Las zonas de 0 LED no salen y se avisa. «Aplicar a todos» no copia las zonas. Se guardan por el nombre de la zona en OpenRGB.


**Lo que hay hoy:** cada dispositivo tiene un único efecto (modo, color, brillo, tramos) y se manda igual a todos sus LED. OpenRGB ya informa de las zonas de cada dispositivo: tu placa tiene 4, con su nombre y su número de LED. La app las cuenta, pero no deja usarlas. El mensaje de OpenRGB para mandar colores por zona está preparado en el código, pero no se usa.

**Propuesta**
1. **En el panel del dispositivo,** un apartado «Zonas» con un interruptor «Igual en todas las zonas», encendido por defecto, que es lo de ahora.
2. **Al apagarlo,** sale la lista de zonas con el nombre de OpenRGB y su número de LED. Cada una puede:
   - **Seguir al dispositivo.**
   - **Tener su propio modo:** Apagada, Estático (con su color), Respiración o Temperatura (con sus tramos y su fuente).
3. **Modos que solo funcionan en todo el dispositivo:** Arcoíris y los efectos propios del dispositivo se aplican siempre a todo. Si se eligen, las zonas se desactivan y se explica por qué, porque el propio hardware los hace para todo el dispositivo.
4. **Vista previa:** una tira con un trozo por zona, en el color que tendrá.
5. **Cómo se manda:** un solo paquete con el color de cada LED según su zona, en vez de uno por zona, para que no parpadee.

**Casos a cuidar**
- **Zonas sin tamaño:** las tiras ARGB en un conector sin configurar aparecen con 0 LED. No se muestran y se avisa de que hay que darles tamaño en OpenRGB.
- **Ajustes guardados:** un dispositivo sin zonas configuradas se comporta exactamente como ahora.
- **«Aplicar este ajuste a todos los dispositivos»:** copia el efecto del dispositivo, pero no las zonas, porque cada dispositivo tiene las suyas.

**Encaja con H2 (las luces avisan):** con zonas, se podría poner en rojo solo una zona en vez de todo.

**Pruebas:** el reparto de colores por zona (qué color va a cada LED) va en la parte común y se prueba sin OpenRGB.

### I6. Editor avanzado de luces (amplía H4) · **pasos 2, 3, 4 y 5 hechos en main (1.4, sin publicar)**

**Hecho:** «Por LED» es un modo más del dispositivo (sale con 2 o más LED, no en «Todos a la vez» ni en las zonas). Al elegirlo, cada LED empieza con el color que llevaba. Debajo sale «Color de cada LED»: un cuadro por LED con su número (nombre de OpenRGB al pasar el ratón), «Todos»/«Ninguno», rueda, hexadecimal y colores rápidos, «Pintar los elegidos» y «Apagar los elegidos». Los LED sin pintar van apagados; se aplica el brillo del dispositivo. Con otro modo, los colores se guardan pero no se usan. «Aplicar a todos» desde «Por LED» deja a los demás en color fijo. (Cambiado tras la prueba del 19/12/2026: mezclar el modo y los colores por LED no dejaba claro qué se estaba usando.)
**Queda:** vista dibujada con el mapa de los teclados, y efectos por LED (paso 7). Los perfiles (paso 6) están hechos en la 1.7: «Combinaciones guardadas», hasta 12 por dispositivo.

**Lo que tiene OpenRGB y nosotros no** (según su ventana de dispositivos):
- Lista de **todos los dispositivos** (placa, RAM, teclado, ratón, ventiladores, tiras…).
- **Zona** y **LED** a elegir: todo el dispositivo, una zona o un solo LED.
- **Vista del dispositivo dibujado**, con cada LED en su sitio y su color (en un teclado, todas las teclas).
- **Color por LED:** pulsas un LED o varios y los pintas. Botones «Aplicar color a la selección» y «Aplicar a todos los dispositivos».
- **Rueda de color** con valores RGB, HSV y hexadecimal, y colores rápidos.
- **Modo** del dispositivo (Directo, Respiración, Arcoíris…) con velocidad, dirección y brillo, según lo que permita cada uno.
- **Guardar y cargar perfiles.**

**Propuesta, por pasos** (cada uno se puede sacar sin esperar al siguiente)
1. **Zonas** (I5). Es la base: sin zonas no hay nada más fino.
2. **Elegir LED.** Dentro de «Avanzado», una lista de LED con su nombre de OpenRGB, para elegir uno o varios y darles color.
3. **Vista dibujada.** Una cuadrícula o una tira con cada LED en su color. Para los dispositivos con mapa de posiciones (teclados, tiras), el dibujo sigue ese mapa. Para los demás, una fila de cuadros.
4. **Rueda de color completa:** RGB, HSV, hexadecimal y colores rápidos.
5. **«Aplicar a la selección» y «Aplicar a todos».**
6. **Perfiles de colores por LED** guardados dentro de Aethervents, con nombre, para cargarlos en un clic.
7. **Efectos propios por LED** (por ejemplo, degradados entre dos colores a lo largo de una tira). Es lo último y lo más grande.

**Qué hay que mirar antes**
- **Qué aprovecha tu equipo.** La placa tiene 4 zonas y la gráfica pocas luces. El editor por LED se nota sobre todo con **tiras ARGB, teclados, ratones y ventiladores con muchos LED**. Es una mejora para quien tenga ese hardware.
- **Dibujo de los dispositivos.** OpenRGB sabe dibujar un teclado con cada tecla porque tiene mapas por modelo. Hay que ver qué parte de eso llega por su protocolo; lo que no llegue se dibuja como una fila de cuadros.
- **No pelear con OpenRGB.** Si el usuario toca los mismos LED desde el propio OpenRGB, gana el último que escribe. Se avisa, igual que con Armoury Crate.
- **Ajustes antiguos.** Quien no abra el editor avanzado sigue como ahora.
- **Interfaz sencilla.** El editor va aparte, en un panel «Avanzado», para no complicar la pantalla normal. Se hace con maquetas antes de escribir código, como el rediseño.

**Pruebas:** el reparto de colores por LED y la forma de guardar los perfiles van en la parte común y se prueban sin OpenRGB, como en I5.
