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
- **Hoy:** el canal entre la app y el servicio deja leer y escribir a cualquier usuario que haya iniciado sesión. Eso incluye cambiar el modo, desbloquear una bomba («No es una bomba») y cambiar las luces. Las protecciones evitan lo peor, pero en un PC compartido otra cuenta podría cambiar tu configuración.
- **Propuesta:** leer, todos los usuarios. Cambiar cosas, solo los administradores. Como alternativa, se puede dar una opción en Ajustes: «Solo los administradores pueden cambiar ventiladores y luces».

### A4. Permisos de la carpeta de ajustes del servicio · Alta · S
- **Hoy:** `%ProgramData%\Aethervents`, donde están `fans.json` (bombas, curvas, modos) y los ajustes del servicio, hereda los permisos normales de Windows. Un usuario sin privilegios puede crear archivos nuevos en ella, aunque no modificar los que ya creó el servicio. El instalador no puede quitar permisos heredados.
- **Propuesta:** el propio servicio fija los permisos al crear la carpeta: control total para SYSTEM y administradores, y solo lectura para el resto.
- **Por qué:** `fans.json` decide qué canales están protegidos como bomba.

---

## B. Seguridad del hardware

### B1. La parte que toca el hardware no tiene pruebas automáticas · Alta · M
- **Hoy:** hay 379 pruebas, todas de la parte común (Core). El servicio no tiene ninguna, y es lo que de verdad escribe en el chip: `FanController` (436 líneas), `HardwareMonitor` y `LightingController`. Las reglas de seguridad sí están probadas, pero no cómo el servicio las aplica a cada canal: descubrir canales, unir grupos, guardar bombas o desbloquear.
- **Propuesta:** separar la parte de LibreHardwareMonitor detrás de una pieza que se pueda simular («chip falso» con canales, RPM y porcentaje). Con ella se prueban casos como: bomba detectada y guardada, canal desbloqueado que vuelve a girar a 4000 RPM, servicio que se para y devuelve todo a la BIOS, o gráfica AMD sin bomba.

### B2. Hardware sin probar sin ninguna marca en la interfaz · Media · S
- **Hoy:** desde la 1.1 se controlan placas de cualquier marca, gráficas AMD y refrigeraciones líquidas por USB, pero nada lo distingue en pantalla del equipo probado. En Iluminación sí aparece «No probado».
- **Propuesta:** etiqueta «No probado» en las tarjetas de ventiladores de chips distintos del de referencia, con un enlace a «Copiar diagnóstico» y una plantilla de GitHub para enviarlo (ver G4).

### B3. Curvas más finas · Media · M
- **Hoy:** cada curva sigue la CPU, la GPU o la más alta de las dos, con una subida y bajada suavizada fija.
- **Propuesta (lo que más piden quienes usan Fan Control):**
  - **Respuesta configurable por curva:** cuánto espera antes de subir o bajar. Así un pico de CPU de dos segundos no acelera los ventiladores.
  - **Más fuentes de temperatura:** el agua de la refrigeración líquida (si la da), la placa o un disco.
  - **Curva mezcla:** el máximo de dos curvas, por ejemplo la de CPU y la de GPU en los ventiladores de la caja.

---

## C. Experiencia de uso

### C1. Primer arranque sin guía · Alta · M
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

### C3. Accesibilidad · Media · M
- **Hoy:** no hay ningún nombre accesible en toda la interfaz. Los botones que solo tienen icono (lápiz, cerrar, recargar) el Narrador los lee sin nombre. Las fichas y tarjetas hechas a medida no siempre muestran dónde está el foco con el teclado.
- **Propuesta:** nombres accesibles en todos los botones de icono, foco visible en fichas, tarjetas y modos, y una prueba completa con el teclado y el Narrador de Windows.

### C4. Nombres de sensores en inglés · Media · M
- **Hoy:** en Monitorización salen los nombres de LibreHardwareMonitor: «Core Average», «GPU Hot Spot», «Memory Available», «Composite Temperature»… El ajuste `Language` existe en `ui.json` pero no se usa.
- **Propuesta:**
  1. Traducir al español los nombres más comunes con una tabla, por ejemplo «Media de núcleos», «Punto más caliente de la GPU» o «Memoria libre». El nombre original sigue en el lápiz, como ahora.
  2. Más adelante, sacar todos los textos de la app a un archivo para ofrecer la app en inglés, ahora que el proyecto es público.

### C5. «Todo en orden» no comprueba nada · Baja · S
- **Hoy:** la línea bajo los ventiladores del Inicio dice «Todo en orden · N activos» siempre.
- **Propuesta:** que use las mismas reglas que las notificaciones. Si hay un aviso activo (temperatura, ventilador parado, bomba lenta), la línea lo dice en amarillo o rojo.

### C6. Notificaciones configurables · Media · M
- **Hoy:** los umbrales son fijos: 90 °C en el procesador, 85 °C en la gráfica y 500 RPM en la bomba. Los avisos son los globos antiguos de la bandeja y no queda registro de ellos.
- **Propuesta:**
  - Umbrales ajustables en Ajustes, con los de ahora como valor por defecto.
  - Notificaciones modernas de Windows, que quedan en el centro de notificaciones.
  - Una lista «Últimos avisos» en la app.

---

## D. Datos

### D1. Historial de solo 10 minutos · Media · M–L
- **Hoy:** el servicio guarda 10 minutos en memoria. Si cierras y abres, o quieres ver qué pasó en la partida de anoche, no hay nada.
- **Propuesta:** guardar en disco un resumen por minuto (mínimo, máximo y media) de los sensores principales durante 7 días. Ocupa poco: unos pocos MB. Las gráficas ganarían rangos de 1 h, 24 h y 7 días.

### D2. Exportar a CSV · Baja · S
- **Propuesta:** un botón «Exportar» en la gráfica de Monitorización que guarda lo que se ve en un archivo que abre Excel.

### D3. Registro de sucesos visible · Media · S–M
- **Hoy:** cuándo se detectó una bomba, cuándo un ventilador volvió a la BIOS o cuándo saltó un aviso solo queda en el registro del servicio, que el usuario no ve.
- **Propuesta:** una lista «Actividad» en Ajustes o en Monitorización con los últimos sucesos, que también se añade a «Copiar diagnóstico».

---

## E. Rendimiento y tamaño

### E1. La descarga pesa 96 MB · Media · M
- **Hoy:** la app y el servicio se publican por separado, y cada uno lleva su propia copia completa de .NET. Además va OpenRGB dentro.
- **Propuesta:** publicar app y servicio compartiendo una sola copia de .NET, o instalar el runtime de .NET aparte desde el instalador. Previsiblemente baja varias decenas de MB, también en las actualizaciones.

### E2. La vigilancia de avisos pide todos los sensores cada 10 s · Baja · S
- **Hoy:** desde la bandeja, para revisar cuatro cosas, la app pide la lectura completa de sensores y el estado de los ventiladores.
- **Propuesta:** una pregunta ligera nueva al servicio, «estado de avisos», que devuelva solo lo necesario. Hay que medir antes y después el consumo de la app en la bandeja, que eran 4,6 MB.

### E3. Medir el arranque con los datos nuevos · Alta · S (lo haces tú)
- La 1.1 apunta en «Copiar diagnóstico» cuánto tarda en encontrar el hardware. Con tus números se decide si hace falta más.

---

## F. Mantenimiento del código

### F1. Pantallas con demasiado código en un solo archivo · Media · M
- **Hoy:** la lógica de Ventiladores tiene 1147 líneas, la de Monitorización 917 y la del Inicio 762. Cuanto más grande, más fácil que un cambio rompa otra cosa sin que se note.
- **Propuesta:** dividir cada una por partes (tarjeta de ventilador, curvas, panel de edición…) y sacar a la parte común las reglas que se puedan probar, como ya se hizo con «Sin ventilador» o el eje de las gráficas.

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

### G2. Licencias en cada versión · Media · S
- **Hoy:** `THIRD-PARTY-NOTICES.md` lo explica, pero las Releases no lo dicen.
- **Propuesta:** que las notas de cada versión enlacen el código fuente exacto de OpenRGB 1.1 (GPL-2.0) y de PawnIO 2.2.0, porque van dentro del instalador.

### G3. Instalar con winget · Baja · S–M
- **Propuesta:** publicar en winget para que se pueda instalar con `winget install Aethervents`. Mejor después de la firma (A2).

### G4. Plantilla «Mi hardware» para issues · Baja · S
- **Propuesta:** una plantilla de GitHub que pida pegar «Copiar diagnóstico» y decir qué funciona y qué no. Sirve para ampliar la compatibilidad con equipos de otras personas.

---

## H. Iluminación

### H1. Un color por zona · Baja · M
- **Hoy:** cada dispositivo tiene un solo color, aunque la placa tiene 4 zonas.
- **Propuesta:** elegir un color o un modo distinto por zona en el panel del dispositivo.

### H2. Las luces avisan · Baja · S
- **Propuesta:** aprovechar las notificaciones. Si salta un aviso de temperatura o de bomba, las luces parpadean en rojo hasta que se resuelve, como opción en Ajustes.

### H3. OpenRGB siempre listo · Media · S–M
- **Hoy:** las luces dependen de que OpenRGB esté abierto con su servidor. La app lo abre al arrancar, pero si se cierra después no se vuelve a abrir solo hasta que entras en Iluminación.
- **Propuesta:** que la app de la bandeja vigile que OpenRGB siga abierto, que lo arranque minimizado y que reconecte sola.

---

## Orden propuesto

| Versión | Qué | Por qué primero |
|---|---|---|
| **1.1.1** (arreglos rápidos) | A1 huella del actualizador · A4 permisos de la carpeta · F2 CI al día · C2 tema claro · F3 botón «Publicar versión» | Seguridad y cosas pequeñas que ya pueden fallar |
| **1.2** (uso diario) | C1 asistente de primer arranque · C4 sensores en español · C5 «Todo en orden» real · C6 avisos configurables · B2 «No probado» · G1 README | Lo que nota quien instala la app por primera vez |
| **1.3** (datos y solidez) | D1 historial de 7 días · D2 CSV · D3 actividad · B1 pruebas del servicio · F1 dividir pantallas · E1 descarga más pequeña | Más información y menos riesgo al seguir creciendo |
| **Más adelante** | A2 firma y G3 winget (cuando SignPath responda) · A3 permisos por usuario · C3 accesibilidad · B3 curvas finas · H1–H3 luces · E2 · G2 · G4 | Dependen de terceros o son de mejora fina |

**Lo que necesito de ti antes de empezar cualquiera:**
- Elegir qué versión o qué puntos hacer.
- Pedir la firma a SignPath (A2), si la quieres.
- Pasarme el «Copiar diagnóstico» con los tiempos de arranque (E3).
