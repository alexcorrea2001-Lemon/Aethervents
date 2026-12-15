# Pendientes y mejoras anotadas

Ideas y correcciones que el usuario ha pedido anotar para hacerlas más adelante. Se marcan al completarlas.

## Dashboard (comentarios tras probar la Fase 2, 2026-12-09)

- [x] **Dashboard personalizable.** Qué tarjetas se ven y su orden, guardado en `ui.json` (hecho 2026-12-11). Falta, a futuro: elegir qué sensores muestra cada tarjeta.
- [ ] **Nombres y agrupación de ventiladores.** Hoy salen como `Fan #1`…`Fan #7` y no se sabe cuál es cuál. Hacer:
  - Permitir renombrar cada ventilador (por ejemplo «Frontal», «Trasero», «Bomba AIO») y guardarlo.
  - Agruparlos: ventiladores de caja, bomba de la AIO y ventiladores de la gráfica (ya se distinguen con «GPU ·»).
  - Tabla de nombres predeterminados para la placa de referencia (ASUS TUF GAMING B660-PLUS WIFI D4) una vez identificados los cabezales físicos.
  - Pista para identificarlos: en la prueba de la Fase 0 la bomba de la AIO MSI MAG CoreLiquid P240 giraba a unos 4200 RPM. En la captura del Dashboard, `Fan #6` marca unas 4066 RPM, así que podría ser la bomba. **Sin confirmar**: hay que verificarlo antes de etiquetarla. La bomba nunca se controla, solo se monitoriza.
- [x] (15/12/2026) Eje estable: temperaturas de 10 en 10 con al menos 20 °C, porcentajes de 0 a 100 y el eje no cambia mientras los datos quepan; al pasar el ratón, raya, punto en cada línea y cajita con «hace N min» y los valores. Antes: **Rediseñar las gráficas.** El usuario las ve «feas». Ideas a valorar: relleno suave bajo la línea, línea más suave, rango del eje más estable (el eje salta entre 30°–45° y 20°–40° según los datos), valor al pasar el ratón y marca de la hora. Mismo cuidado con la memoria (sin librerías externas).

## Ya previsto en la hoja de ruta (Fase 2, segunda entrega)

- [ ] Historial de 7 días en disco.
- [x] Alertas con notificación (15/12/2026, sin probar): aviso de Windows desde la bandeja (cada 10 s, también con la ventana cerrada) si CPU ≥ 90 °C o GPU ≥ 85 °C (se rearma al bajar 5 °C), si un ventilador que giraba no gira con ≥ 40 %, si la bomba baja de 500 RPM, o si el servicio se detiene. Se repite cada 10 min mientras dure. Lo controla el interruptor «Notificaciones» de Ajustes.
- [ ] Exportación a CSV.
- [x] Renombrar y ocultar sensores.

## Comprobaciones menores

- [x] Memoria total: el Dashboard indicaba 33,8 GB porque leía «Virtual Memory» (física + archivo de paginación). Ahora usa «Total Memory».
- [ ] Comparar 3 o 4 lecturas con HWiNFO o Fan Control (temperatura de CPU y GPU, algún ventilador).

## Monitoring (comentarios tras ver el vídeo, 2026-12-10)

- [x] Los «Distance to TjMax» aparecían como temperaturas calientes. Son un margen en grados, no una lectura: el servicio ya no los envía.
- [x] Los «Warning/Critical Temperature» de los discos aparecían en rojo. Son umbrales del disco, no lecturas: el servicio ya no los envía.
- [x] La gráfica se salía de la pantalla al bajar por la lista: ahora queda fija arriba y solo se desplaza la lista (ventana mínima 660 px de alto).
- [x] Marcas del eje Y raras (45°, 33°, 20°): ahora son múltiplos de 1, 2, 5 o 10 (`ChartScale`).
- [x] Sensores de ruido ocultos por defecto (D3D Copy…, carga por hilo y núcleo, voltaje por núcleo, «Voltage #N»), visibles con el interruptor «Ocultos». Lápiz en cada fila para renombrar y mostrar u ocultar.
- [x] Ventiladores: nombre propio, función (caja, CPU/radiador, bomba, sin conectar) y agrupación en el Dashboard. Los marcados «sin conectar» no se muestran.
- [x] Identificación en el equipo de referencia (prueba del usuario, 2026-12-10): **Fan #2** = ventiladores del radiador de la AIO (controla los dos); **Fan #3** = lectura del segundo ventilador del radiador, que sube cuando se identifica Fan #2 y no responde a su propio control (probablemente `CPU_OPT`, que en ASUS copia a `CPU_FAN`); **Fan #5** = ventiladores de la caja; **Fan #1 y #4** = vacíos (0 RPM); **Fan #6** = bomba; **Fan #7** = vacío al 100 %.
- [x] **Unir canales** (aprobado por el usuario el 2026-12-10, para la próxima versión de Fan Control). Caso real: Fan #2 y Fan #3 son los dos ventiladores del radiador, pero solo Fan #2 manda.
  - Botón «Unir con…» en la tarjeta de un canal para elegir el canal que manda; se puede deshacer.
  - Una sola tarjeta con nombre propio («Radiador»), un solo control (Auto / Manual / BIOS / Identificar) que actúa sobre el canal que manda, y las RPM de todos («845 y 850 RPM»).
  - El canal unido deja de salir por separado en Fan Control y en el Dashboard.
  - Seguridad: la detección de «ventilador parado» vigila todas las lecturas del grupo.
  - Se guarda en el servicio (`fans.json`), no solo en la interfaz, para que la seguridad lo tenga en cuenta. `Fan #6` (unos 4070 RPM con el control al 24 %) casi seguro es la bomba de la AIO; `Fan #1`, `#4` y `#7` marcan 0 RPM y no parecen tener nada conectado; `Fan #3` está fijo al 60 %.

## Notas para la Fase 3

- La función «Bomba» se guarda hoy solo en `%AppData%\Aethervents\sensors.json` (por usuario) y solo cambia lo que se ve. La protección real de la bomba **no puede depender de ese archivo**: en la Fase 3 el servicio necesitará su propia lista de canales de bomba en `service.json`, y mientras no esté definida debe tratar como bomba cualquier canal con más de 2500 RPM.
- Herramienta de identificación: girar un ventilador a la vez (con los límites de la Fase 0) para que el usuario vea cuál es y lo nombre.

## Fase 3, segunda entrega

- [x] Curvas por temperatura y modos Silencioso · Equilibrado · Rendimiento · Máximo.
- [x] Editor de curvas propias (modo Personalizado: curva de placa con temperatura elegible y curva de gráfica).
- [x] Biblioteca de curvas como en Fan Control: crear, duplicar, borrar y asignar cualquier curva a cualquier ventilador (2026-12-10).
- [x] Arreglado: al pulsar un modo, el sondeo devolvía el anterior durante un momento.
- [x] Menú de la bandeja con los modos.
- [x] Guardar la configuración de cada canal y restaurarla al arrancar el servicio.
- [x] Ocultar los controles en los canales bloqueados.
- [x] «No es una bomba» en el panel de editar ventilador (15/12/2026, sin probar): pide confirmación, no deja desbloquear lo que gira a más de 2500 RPM, lo recuerda en `fans.json` (`NotPumpControlIds`) y, si más adelante gira como una bomba, la vuelve a proteger.
- [ ] Que marcar «Bomba» en Monitoring bloquee también el canal en el servicio (hoy solo lo detecta por RPM).
- [x] Ventiladores de la gráfica NVIDIA. A petición del usuario, controlados no se paran nunca (mínimo 30 %): el modo 0 RPM hacía que arrancaran y pararan cada pocos segundos en reposo. En BIOS vuelve el modo de fábrica.
- [x] Gráficas AMD (1.1). Intel queda fuera hasta poder probarla.
- [ ] Decidir qué usuarios pueden cambiar los ventiladores por IPC (hoy, cualquier usuario autenticado del equipo; las protecciones evitan daños).

## Idioma de la interfaz (pedido 2026-12-10)

- [x] Poner en español los nombres que siguen en inglés, en el menú lateral y en los títulos de cada pantalla:
  - Dashboard → **Inicio**
  - Fan Control → **Ventiladores**
  - RGB Control → **Iluminación**
  - Monitoring → **Monitorización**
  - Profiles → **Perfiles**
  - Settings → **Ajustes**
- [ ] Repasar el resto de textos en inglés (menú de la bandeja, avisos, «BIOS» se mantiene).
- [ ] Aprovechar el ajuste `Language` que ya existe en `ui.json` para sacar todos los textos a un archivo de recursos: español por defecto y opción de inglés más adelante.

## Ventiladores, cierre (2026-12-10)

- [x] Ocultar los ventiladores que no giran: se ocultan solos los de la placa que no han girado (Fan #1, #4 y #7 en el equipo de referencia) y se puede ocultar o mostrar cualquiera desde su lápiz. Sección «Ocultos» al final de Ventiladores; tampoco salen en el Inicio.
- [x] Poner nombre desde Ventiladores (lápiz de cada tarjeta). El nombre es el mismo en Inicio, Monitorización y Ventiladores.

## Ventiladores, ajustes de diseño (2026-12-10)

- [x] Tarjeta de la bomba más limpia: línea corta bajo el nombre y etiqueta «Protegida» (el motivo completo, al pasar el ratón).
- [x] Curvas de serie y propias separadas; las de serie no muestran nombre ni «Reacciona a», solo qué hacen y su gráfica.
- [x] Desplegable «Sigue» por apartados: modo general, de serie, tus curvas y otros.
- [x] Mínimo de los ventiladores al 20 % (antes 30 %). Si alguno se para a tan poca velocidad, vuelve a la BIOS a los 6 s y avisa.

## Ventiladores e Inicio, mejoras de diseño (pedido 2026-12-10, solo anotado)

Pantalla de Ventiladores, estética:
- [x] Mejorar el aspecto de toda la pantalla de Ventiladores: icono en círculo, RPM grandes, barra fina con la velocidad actual, borde de acento al editar; orden nuevo (modo general, ventiladores, ocultos y, al final, curvas).
- [x] La barra de velocidad solo aparece cuando el ventilador está en **Manual**, en una fila propia bajo la tarjeta.
- [x] El botón **Identificar** está dentro del panel del lápiz; mientras gira, la tarjeta lo indica.
- [x] Rediseñar la tarjeta **Modo general**: fichas con nombre, texto corto y miniatura de la curva, separadas en «De serie» y «Tus curvas»; dice cuántos ventiladores la siguen.

Pantalla de Inicio:
- [x] Cambiar la velocidad de los ventiladores desde Inicio: botones del modo general en la tarjeta de ventiladores.
- [x] Personalizar el Inicio: botón «Personalizar» para mostrar u ocultar cada tarjeta, cambiar su orden, quitar las gráficas y el cambio rápido. Se guarda en `ui.json`. Falta: rediseñar las gráficas.

## Rediseño de pantallas (2026-12-11, en el lienzo de opciones de diseño)

- [x] Las RPM y los MHz se escriben sin punto de miles: «1080», no «1.080».
- [x] Ventiladores: diseño B (mosaico con medidores), modo general en una línea con desplegable (opción 3), pestaña «Curvas» y edición en panel lateral.
- [x] Inicio: diseño A2 (cifras grandes con línea, modo de ventiladores en tarjeta propia, ventiladores con barra, memoria en cuadritos, discos con espacio ocupado). Falta: la letra de cada disco (LibreHardwareMonitor no la da; habría que cruzarla con Windows).
- [x] Monitorización: vistas Resumen (C, columnas por componente) y Detalle (A, lista de componentes y tabla con mínimo, máximo, media y línea de 10 min). El usuario eligió las dos.

## Fase 4: iluminación (primera entrega, 2026-12-11)

Hecho:
- [x] Cliente del SDK de OpenRGB (protocolo hasta la versión 4), lista de dispositivos y envío de colores.
- [x] Modos Apagada, Estático, Respiración, Arcoíris y Temperatura (tramos, paso suave, CPU/GPU/la más alta).
- [x] Brillo, velocidad, activar o desactivar cada dispositivo; RAM apagada por defecto; «No probado» fuera de placa y gráfica.
- [x] Pestaña Iluminación, submenú en la bandeja y apertura de OpenRGB desde la app.

Pendiente:
- [x] Probar en el equipo de referencia (placa ASUS Aura y gráfica Gigabyte RGB Fusion 2.0): funciona (2026-12-11).
- [x] Ajuste propio por dispositivo (modo completo) y tarjeta de Iluminación en Inicio (2026-12-11, pendiente de probar en el equipo): diseño en `docs/superpowers/specs/2026-12-11-iluminacion-por-dispositivo-design.md`.
- [ ] Color distinto por zona dentro de un dispositivo.
- [x] Usar los efectos propios del hardware (modos de OpenRGB) cuando el usuario lo prefiera: no gastan CPU (2026-12-12, **sin probar en el equipo**). Modo «Del dispositivo» en el panel de cada dispositivo: elige uno de sus modos de OpenRGB, con color, velocidad y brillo.
- [x] Rueda de color completa (2026-12-12, pendiente de ver): tono y saturación en la rueda, más muestras y HEX. Solo sale en los modos con color (Estático, Respiración, Del dispositivo). Cada tramo del modo Temperatura abre la rueda al pulsar su círculo de color.
- [x] Avisar si Armoury Crate, RGB Fusion o Gigabyte Control Center están abiertos (2026-12-12, pendiente de probar: los nombres de proceso son los habituales, sin confirmar).
- [x] Al desactivar, volver a cargar el perfil del usuario en OpenRGB (2026-12-12, **sin probar en el equipo**): el usuario elige el perfil en Iluminación («Al dejar de controlar las luces»); por defecto no se hace nada.

## Fase 7: anotado (2026-12-11)

- [x] El instalador incluye OpenRGB 1.1 portable (14/12/2026, sin probar en el equipo); la app lo abre sola con el servidor SDK si no conoce otro OpenRGB.
- [x] Instalador de Inno Setup sin firmar (14/12/2026, sin probar en el equipo): servicio, PawnIO, OpenRGB, inicio con Windows, desinstalación. Ver `instalador.md`.
- [ ] Probar el instalador en el equipo: instalar encima de la copia actual, desinstalar y reinstalar (ver `lista-de-pruebas.md`).
- [ ] Pasar a 1.0.0 y crear la etiqueta `v1.0.0` cuando la lista de pruebas esté hecha.
- [ ] Firma (SignPath) y aviso de versión nueva cuando el repositorio sea público.

## Pantalla pequeña y OpenRGB (pedido 2026-12-11)

- [x] **Pantalla pequeña (hecho en Iluminación, Inicio y paneles laterales, 2026-12-11; pendiente de ver en pantalla):** en Iluminación, con la ventana estrecha, la tarjeta «Color según la temperatura» se aprieta (título cortado, filas de tramos montadas, botones «Volver a los de fábrica» y «Paso suave» pisándose). Revisar todas las pestañas con ventana pequeña: que las columnas pasen a una sola y que las filas con varios controles se partan en dos líneas.
- [x] Quitada la tarjeta «OpenRGB» de Iluminación (ruta y «Abrir OpenRGB ahora»). La ruta se aprende sola de OpenRGB cuando está abierto y se guarda en `ui.json`; el botón «Abrir OpenRGB» del Inicio sigue si ya se conoce.
- [ ] Pantalla pequeña, lo que falta: Monitorización (la tabla de Detalle suma unos 500 px de columnas fijas más la lista de 210 px: con la ventana al mínimo no cabe) y Ajustes; revisar también la cabecera «Modo general» de Ventiladores.
- [x] Monitorización: la gráfica de abajo se separa por unidad (°C, RPM, %, MHz, W, V, GB), cada una con su escala (2026-12-11, pendiente de ver). El Resumen pasa a dos columnas con la ventana estrecha.
- [x] Monitorización, Detalle con ventana pequeña (2026-12-11, pendiente de ver en pantalla): con la ventana estrecha (< 900 px) la lista de componentes se oculta y pasa a un desplegable encima de la tabla, que ocupa todo el ancho con todas sus columnas.
- [x] Monitorización (2026-12-12, pendiente de ver en pantalla): el Resumen con ventana estrecha ya no deja huecos bajo las tarjetas (panel `ColumnsPanel`: cada tarjeta va a la columna más baja); la gráfica solo aparece cuando hay sensores elegidos; el límite de 6 sensores pasa a ser de 10 por gráfica (cada unidad reutiliza los colores, sin tope total) y cada gráfica lleva su propia leyenda debajo.

- [x] Temperatura: tarjeta rediseñada (tramos con Desde/Hasta alineados, tramo actual marcado «AHORA»), las filas se reordenan y recalculan al editar límites, «Añadir tramo» parte el hueco más ancho con un color intermedio y la mezcla suave se acorta en tramos estrechos (sin probar en pantalla).
- [x] Quitado el «ajuste general» de la interfaz (12/12/2026): cada dispositivo tiene su ajuste completo, «Aplicar este ajuste a todos» en su panel, «Todos a la vez» (modo) en la pestaña, y el Inicio y la bandeja cambian el modo de todos. Sin probar en pantalla.
- [x] Panel «Iluminación del dispositivo» más grande (14/12/2026, sin ver en pantalla): ocupa casi todo el ancho disponible, hasta 960 px (antes 620), y los seis modos caben en una fila con la ventana grande.

## Fase 5: descartada (2026-12-14)

Se hicieron perfiles, reglas por juego y reglas por temperatura, pero al probarlos no gustaron y se quitaron enteros
(pestaña, servicio, Inicio y bandeja). El código sigue en el historial de git (commits «Perfiles: …» y «Reglas por
temperatura: …») por si algún día se recupera alguna idea. El archivo `profiles.json` que haya quedado en ProgramData ya
no se usa y se puede borrar.

- [x] «Parado» solo cuando el ventilador lee 0 RPM y no recibe potencia; si recibe potencia y no gira, «0 RPM» y el aviso
  «no gira con el N %: ¿hay ventilador conectado?» (Ventiladores e Inicio).
- [x] Conectores vacíos (Fan #1, #4 y #7 en el equipo de referencia): si no han girado nunca desde que arrancó el servicio dicen
  «Sin ventilador» (Ventiladores, Inicio y diagnóstico). Fan #7, bloqueado por estar al 100 % sin RPM, ya no se llama «bomba».
  El servicio sigue escribiendo el porcentaje en esos canales: es inofensivo y evita bloquear un ventilador real parado por la BIOS.

## Fase 6: optimización y pruebas (primera entrega, 2026-12-14)

Diseño en `docs/superpowers/specs/2026-12-14-fase6-rendimiento-y-diagnostico-design.md`. Sin probar en el equipo.

- [x] Ajustes > Rendimiento: RAM y CPU del servicio y de la ventana en vivo; el servicio apunta la media en su registro cada 10 minutos.
- [x] «Copiar diagnóstico» en Ajustes > Rendimiento.
- [x] «Subiendo al N %» que no llegaba nunca: el servicio y la tarjeta usan la misma tolerancia (±3 puntos).
- [x] Lista de pruebas en el equipo: `docs/Development/lista-de-pruebas.md`.
- [ ] Optimizar con los números del usuario si el servicio pasa de 50 MB o de un 1 % de CPU de media con la ventana cerrada.

## Rediseño (15/12/2026)

- [x] Rediseño visual de todas las pantallas según las imágenes del usuario (Inicio, Ventiladores, Curvas, Iluminación, Monitorización, Ajustes), sin cambiar funciones.
- [x] Quitado el interruptor general «Controlar las luces», la tarjeta «Al dejar de controlar las luces» y «No controlar las luces» de la bandeja: las luces siempre las controla Aethervents; cada dispositivo conserva su interruptor. Si estaban desactivadas, la app las activa al abrirse.
- [x] Barras del Inicio sin tirador; eje de la gráfica de curvas de 10 en 10.
- [x] Al salir del todo y volver a abrir, la app «no coge nada»: el usuario cerraba también el servicio desde el Administrador de tareas. Ahora la barra de estado tiene «Iniciar servicio» (pide permiso de administrador), la app comprueba cada 2 s mientras no hay servicio, y el instalador hace que Windows lo reinicie también si se cierra a la fuerza (`sc failureflag`). Además, «Salir» termina el proceso como mucho a los 3 s.
- [x] Icono de ventilador propio (la fuente de Windows no tiene: E9CA es un termómetro).

## Siguiente versión (después de la 1.0.0), pedido el 15/12/2026 — solo apuntado

- [x] Ventana pequeña (15/12/2026, sin ver en pantalla): en Detalle de Monitorización, con la ventana estrecha se quitan «Media» y la línea de 10 min para que quepa el nombre y el buscador se encoge; en Ventiladores el texto del modo general se recorta en vez de salirse. El resto ya se adaptaba.
- [x] Más hardware (15/12/2026, sin probar en esos equipos): ventiladores del chip de cualquier placa (MSI, Gigabyte, ASRock…), gráficas AMD y refrigeraciones líquidas por USB (Corsair, NZXT, Lian Li… vía LibreHardwareMonitor). Los canales que se llaman «Pump» quedan protegidos desde el principio. Las luces de otras marcas ya iban por OpenRGB.
- [x] Repositorio público (15/12/2026, lo hizo el usuario). Versión 1.0.0 publicada en Releases (etiqueta `v.1.0.0`).
- [x] Ajustes > Acerca de > «Buscar actualizaciones» (15/12/2026, sin probar): mira la última Release de GitHub, y si es más nueva ofrece «Descargar e instalar» (solo descarga de github.com por HTTPS), ejecuta el instalador en silencio y Aethervents se vuelve a abrir sola. Solo se conecta al pulsar el botón.
- [x] Arranque más rápido (15/12/2026, sin medir en el equipo): el servicio abre primero procesador y gráfica y los publica, y después placa, memoria, discos y refrigeraciones; la app dice «Buscando el hardware…» y pregunta cada 2 s mientras busca; los tiempos salen en el registro y en «Copiar diagnóstico». Lo de abajo era el análisis:
- (análisis) A veces, al abrir la app, tarda mucho en encontrar el hardware (15/12/2026). Posibles causas vistas en el código:
  el servicio abre todo el hardware de golpe (`Computer.Open()` con CPU, GPU, memoria, placa y discos), que tarda varios
  segundos, sobre todo justo después de encender el PC (carga de PawnIO, discos, NVIDIA); y la app solo vuelve a preguntar
  al servicio cada 5 s, así que si la primera vez no estaba listo puede esperar hasta 5 s más. Plan: medir cuánto tarda
  cada parte (apuntarlo en el registro y en «Copiar diagnóstico»), abrir primero CPU y GPU y después placa y discos,
  preguntar cada segundo mientras no haya hardware, y mostrar «Buscando hardware…» en vez de pantallas vacías.
- [ ] Firma del instalador con SignPath (el repositorio ya es público; la solicitud la hace el usuario).
- [ ] Publicar la 1.1.0 cuando el usuario la pruebe: subir `<Version>` a 1.1.0 y crear la Release `v1.1.0` (la etiqueta la crea el usuario en GitHub).
