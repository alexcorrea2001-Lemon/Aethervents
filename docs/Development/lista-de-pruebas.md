# Lista de pruebas en el equipo

Todo lo que está hecho pero **no se ha probado en el equipo de referencia** (ASUS TUF B660-PLUS WIFI D4, RTX 3070 Gigabyte
Eagle OC, i5-12600KF, MSI MAG CoreLiquid P240). Ve marcando cada punto. Si algo falla: Ajustes > Rendimiento >
**Copiar diagnóstico**, pégalo en el chat y añade una captura.

## 1. Consumo (Fase 6)

- [ ] Abre Ajustes > Rendimiento con la ventana abierta y apunta la RAM y la CPU del servicio y de la ventana.
- [ ] Cierra la ventana (queda el icono de la bandeja) y déjala así 15 minutos. Vuelve a abrir Ajustes > Rendimiento y apunta la RAM del servicio. Objetivo: **menos de 50 MB**.
- [ ] Con la ventana cerrada, abre el Administrador de tareas > Detalles y mira «Memoria (conjunto de trabajo privado)» de `Aethervents.Service` y `Aethervents`. Debe coincidir más o menos con lo de Ajustes.
- [ ] Pulsa «Copiar diagnóstico», pégalo en el chat y comprueba que no sale tu nombre de usuario ni rutas.

## 2. Ventiladores

- [ ] Los conectores sin ventilador (Fan #1, #4, #7) dicen «Sin ventilador», con «—» en el anillo (sin porcentaje), sin desplegable ni «Protegida», y no cuentan en «lo siguen N ventiladores» (en el equipo de referencia: 2).
- [ ] La gráfica en reposo (0 %) sigue diciendo «Parado».
- [ ] Ya no se queda «subiendo al 31 %» para siempre cuando el chip lee 29 %: debe decir «lo controla Aethervents».
- [ ] Comparar 3 o 4 lecturas con HWiNFO o Fan Control: temperatura de CPU, de GPU y las RPM de un ventilador y de la bomba.
- [ ] Confirmar que `Fan #6` (unas 4066 RPM) es la bomba de la AIO.

## 3. Iluminación

- [ ] Panel «Iluminación del dispositivo» más ancho: con la ventana grande caben los seis modos en una fila.
- [ ] Modo «Del dispositivo» en la placa y en la gráfica: elegir un efecto propio (por ejemplo «Rainbow Wave»), cambiar velocidad, brillo y color.
- [ ] «Al dejar de controlar las luces»: elegir un perfil de OpenRGB, desactivar el control y ver que vuelve ese perfil.
- [ ] Abrir Armoury Crate, RGB Fusion o Gigabyte Control Center con el control activado: debe salir el aviso. Si no sale, apunta el nombre del proceso en el Administrador de tareas (los nombres que busca la app son suposiciones).
- [ ] Tarjeta de temperatura: añadir y editar tramos, ver que «Desde» y «Hasta» concuerdan y que el tramo de ahora sale marcado «AHORA».
- [ ] Sin «ajuste general»: cambiar un dispositivo, «Aplicar este ajuste a todos», «Todos a la vez» y el cambio de modo del Inicio y de la bandeja.

## Instalador (Fase 7)

- [ ] Antes: cierra la copia que usas ahora y, si diste de alta el servicio a mano, déjalo (el instalador lo reutiliza).
- [ ] Al abrir `Aethervents-Setup-….exe` sale SmartScreen («Windows protegió su PC»): «Más información» > «Ejecutar de todas formas». Es porque aún no está firmado.
- [ ] Páginas: bienvenida, licencia, compatibilidad y permisos, carpeta, componentes (PawnIO no sale si ya lo tienes), opciones; «Otros programas» solo si hay alguno abierto.
- [ ] Al terminar: Aethervents en el menú Inicio, el servicio «Aethervents» en marcha (Servicios de Windows) y los ventiladores como estaban.
- [ ] Con las luces activadas y sin otro OpenRGB abierto, Aethervents abre solo el OpenRGB de `C:\Program Files\Aethervents\OpenRGB`.
- [ ] Reiniciar: la app aparece en la bandeja si marcaste «Abrir Aethervents en la bandeja al iniciar Windows», y en Ajustes la casilla de inicio está marcada.
- [ ] Desinstalar desde Configuración > Aplicaciones: los ventiladores vuelven a la BIOS, pregunta si borrar ajustes, avisa de que PawnIO se queda.

## Versión 1.1

- [ ] Al encender el PC y abrir la app: sale «Buscando el hardware…» y primero aparecen procesador y gráfica, después ventiladores y discos. En Ajustes > Rendimiento > «Copiar diagnóstico» sale la línea «Arranque del hardware: …».
- [ ] Ventana al mínimo: Monitorización > Detalle se lee (sin «Media» ni línea de 10 min); Ventiladores, Iluminación, Inicio y Ajustes sin cosas cortadas o montadas.
- [ ] Ajustes > Acerca de > «Buscar actualizaciones»: con la 1.0.0 publicada dice «Tienes la última versión».
- [ ] Cuando se publique una versión más nueva: «Descargar e instalar» descarga, pide permiso, se instala y la app se vuelve a abrir sola con los ventiladores como estaban.
- [ ] Si tienes otro equipo (otra placa, gráfica AMD o refrigeración líquida por USB): Ventiladores muestra sus canales y la bomba sale protegida.
- [ ] Gráficas de Monitorización: el eje de temperaturas va de 10 en 10 y no salta entre refrescos; al pasar el ratón sale la hora («Hace 1 min 20 s») y el valor de cada línea.
- [ ] Fan #7 (conector vacío protegido): en su panel sale «No es una bomba»; pide confirmación y, al aceptar, deja de estar protegido. Con Fan #6 (la bomba de verdad, a 4000 RPM) dice que no se puede.
- [ ] Notificaciones: con la ventana cerrada, cerrar el servicio desde el Administrador de tareas saca el aviso «Servicio de Aethervents detenido» en unos 10 s.

## Versión 1.1.1

- [ ] Ajustes > Apariencia: cambiar de Oscuro a Claro y volver. Todo cambia al momento (gráficas, puntos de temperatura, estado del servicio, curvas), sin reiniciar. Manda capturas del tema claro de cada pantalla: lo que se vea mal se arregla.
- [ ] Cambiar el color de acento: también cambia al momento en las tarjetas del Inicio.
- [ ] Tras instalar la 1.1.1: en el Explorador, `C:\ProgramData\Aethervents` > Propiedades > Seguridad. Solo SYSTEM y Administradores tienen «Control total»; Usuarios, solo lectura.
- [ ] La app sigue guardando bien: cambiar una curva y un color, reiniciar el PC y comprobar que siguen.
- [ ] Cuando haya una versión más nueva que la 1.1.1: «Descargar e instalar» funciona igual que antes (ahora comprueba la huella antes de instalar).

## Versión 1.4.0

- [ ] **C7 Ajustes:** a la izquierda salen General, Avisos, Sensores, Registro y diagnóstico, Acerca de. Al pulsar cada uno cambia el contenido y arriba sale su icono, título y frase. Todas las opciones de antes siguen (tema, acento, animaciones, iniciar con Windows, al cerrar, avisos, últimos avisos, actividad, frecuencia, consumo, diagnóstico, versión, guía, actualizaciones, privacidad). «Guardar» sigue funcionando.
- [ ] **C8 Monitorización:** cada apartado lleva su icono a la izquierda: termómetro (Temperaturas), medidor (Uso), reloj (Reloj), rayo (Potencia), pila (Voltajes), ventilador (Ventiladores), deslizadores (Control), disco (Datos). También en el Resumen y en el detalle de cada componente. En tema claro se ven bien.
- [ ] **C9 Personalizar el Inicio:** cada tarjeta sale con icono, nombre y frase, agrupadas en «Cifras grandes» y «Tarjetas de abajo». Al ocultar una, su texto se ve más apagado. Las flechas siguen ordenando. «Volver a lo de serie» lo enseña todo otra vez.

- [ ] **I5 Zonas (placa base, 4 zonas):** en Iluminación, abre la placa. Debajo del editor sale «Zonas» con «Igual en todas las zonas» encendido; todo se ve como antes.
  - Apágalo: salen las zonas con su número de LED y una tira de colores. Enciende «Propio» en una: arriba sale «Editando la zona…», solo hay Apagada, Estático, Respiración y Temperatura. Ponla en rojo fijo y comprueba en la placa que **solo esa zona** cambia, sin parpadeos.
  - «Volver al dispositivo» y cambia el color general: las demás zonas cambian, la roja no.
  - Pon el dispositivo en Arcoíris: sale el aviso de que las zonas no se usan y todo hace arcoíris. Vuelve a Estático: la zona roja vuelve.
  - Cierra y abre la app (o reinicia): la zona sigue en rojo.
  - Vuelve a encender «Igual en todas las zonas»: todo igual otra vez.
  - Si alguna zona sale con 0 LED, aparece el aviso de darle tamaño en OpenRGB.

- [ ] **H6 «Exportar»:** en Monitorización, «Exportar» se ve bien (no gris oscuro) en tema oscuro y claro, y se nota que es un botón.

- [ ] **I6 Por LED (placa base, 4 LED):** abre la placa en Iluminación. En «Modo» sale la tarjeta «Por LED». Elígela: la placa no cambia de color y debajo sale «Color de cada LED» con 4 cuadros.
  - Elige el cuadro 1, rojo, «Pintar los elegidos». Mira qué luz cambia en la placa (anota cuál es cada número).
  - Pinta el 2 de azul y el 3 de verde: ¿se ven separados o todos en el mismo sitio?
  - «Apagar los elegidos» con el 4: queda negro y se apaga.
  - Cambia el brillo: bajan todos.
  - Elige Temperatura: el apartado desaparece y todo sigue la temperatura. Vuelve a «Por LED»: tus colores vuelven.
  - La lista de dispositivos dice «Por LED». Cierra y abre la app: sigue igual.

- [ ] **H6 «Exportar»:** en Monitorización, «Exportar» se ve bien (no gris oscuro) en tema oscuro y claro, y se nota que es un botón.

- [ ] **I6 LED uno a uno (placa base, 4 LED):** abre la placa en Iluminación, pon el modo en Estático. Debajo sale «LED uno a uno» con 4 cuadros numerados.
  - Pulsa el cuadro 1, elige rojo y «Pintar los elegidos»: el cuadro 1 sale rojo con un punto blanco. Mira en la placa qué luz cambia (anota cuál es cada número).
  - Pinta el 2 de azul, el 3 de verde: ¿se ven separados en la placa o todos en el mismo sitio?
  - Cambia el brillo del dispositivo: los LED pintados también bajan.
  - Pon Arcoíris: sale el aviso y todo hace arcoíris. Vuelve a Estático: los colores vuelven.
  - «Quitar su color» con el 1 elegido: vuelve al color del dispositivo. «Quitar todos»: todo igual otra vez.
  - Cierra y abre la app: los colores siguen.
  - Si tienes el ratón G203 y sale en OpenRGB, prueba también con él.

## Versión 1.3.0

- [ ] **Tamaño (E1), lo más importante de probar:** instala la versión de «ultima» encima de la que tienes. Si no tienes .NET 10, sale «Descargando .NET» con su barra y sigue solo. Al terminar, la app abre y el servicio funciona (Inicio con datos, ventiladores y luces).
- [ ] `C:\Program Files\Aethervents` ocupa unos 65 MB (clic derecho › Propiedades) y en `Aplicacion` solo quedan unos pocos archivos.
- [ ] Actualizar desde la app (Ajustes › Buscar actualizaciones) también funciona cuando llegue la 1.3.
- [ ] Actividad: en Ajustes, bajo «Últimos avisos», sale «Actividad» con «Servicio iniciado: hardware listo en N s» y «Conectado a OpenRGB». Cambia el modo general de ventiladores y pulsa «Actualizar»: aparece «Modo general de ventiladores: …». «Copiar diagnóstico» incluye «Actividad reciente».
- [ ] Historial: tras tener el PC encendido un par de horas, en Monitorización elige un sensor y el rango «1 h»: se ve la última hora. «24 h» y «7 días» se van llenando con los días. Al reiniciar el PC no se pierde lo anterior.
- [ ] En `C:\ProgramData\Aethervents\history` hay un archivo por día de unos 2 MB como mucho.
- [ ] «Exportar»: guarda el archivo, ábrelo con Excel. Las columnas salen separadas, los decimales con coma y los acentos bien.
- [ ] Pon la gráfica en «Apagada» con el lápiz, ve a Monitorización y vuelve a Iluminación: sigue «Apagada». Cambia también el color general y apaga un dispositivo con su interruptor: al volver, todo sigue igual.

## Versión 1.2.0

- [ ] **Fallo H5 (conocido en la 1.2.0, arreglado en la 1.3):** al volver a Iluminación se pierde el modo propio de cada dispositivo.
- [ ] «No es una bomba» (en un ventilador bloqueado que no sea la bomba): sale el aviso de Windows con el escudo; al aceptarlo sale la pregunta «¿Seguro…?» y, al decir que sí, el ventilador se desbloquea. Si cancelas el aviso de Windows, sale «No se dio el permiso de administrador» y no cambia nada.
- [ ] «Todo a la BIOS» sigue funcionando sin pedir permiso.
- [ ] OpenRGB oculto: cierra OpenRGB (bandeja > Salir) y reinicia el PC. Las luces funcionan, en la bandeja **no** sale el icono de OpenRGB y en el Administrador de tareas (Detalles) aparece `OpenRGB.exe`.
- [ ] Con OpenRGB cerrado del todo, en Inicio sale «Abrir OpenRGB»: al pulsarlo se abre su ventana.
- [ ] Guía de primeros pasos: al abrir la app tras actualizar sale la guía (también a quien ya la usaba, una sola vez).
- [ ] Paso 1: «Identificar» pone ese ventilador al 100 % y sale la cuenta atrás; la bomba (Fan #6) sale protegida y sin botón; Fan #1, #4 y #7 no salen y se nombran abajo. Los nombres que escribas salen después en Ventiladores e Inicio.
- [ ] Paso 2: elegir Equilibrado → en Ventiladores todos (menos la bomba) siguen el modo general.
- [ ] Paso 3: salen la placa y la gráfica; elegir Color fijo y un color → las luces cambian al terminar.
- [ ] «Saltar la guía» no cambia nada y la guía no vuelve a salir sola. Ajustes › Acerca de › «Abrir la guía» la vuelve a abrir.
- [ ] Tema claro: la guía se ve bien.
- [ ] Monitorización en español: «Media de núcleos», «Punto más caliente de la GPU», «Memoria libre», «Temperatura general», «Pila de la BIOS»… Los grupos «Memoria virtual» y «Memoria total». Los ventiladores siguen como «Fan #2». Al abrir el lápiz de un sensor sale «Nombre original: Core Average». Apunta los que sigan en inglés.
- [ ] Inicio, línea bajo los ventiladores: con todo bien, punto verde y «Todo en orden · N activos». No hace falta provocar un fallo a mano (parar un ventilador con la mano o desenchufarlo encendido no es buena idea): si algún día salta un aviso de Windows, comprueba que esta línea dice lo mismo, en amarillo o rojo.
- [ ] Ajustes › Notificaciones: tres deslizadores (procesador, gráfica, bomba) y dos interruptores (ventilador parado, servicio detenido). Con las notificaciones apagadas se ven en gris.
- [ ] Prueba sin peligro: baja «Procesador muy caliente» a 60 °C, pulsa Guardar y pon el PC a trabajar (un juego o un vídeo pesado). Debe salir el aviso de Windows, el Inicio lo dice en rojo y aparece en «Últimos avisos». Después pulsa «Valores recomendados» y Guardar.
- [ ] «Borrar la lista» vacía «Últimos avisos». La lista sigue ahí al cerrar y abrir la app.
- [ ] Ventiladores en tu equipo: ninguno lleva «No probado» ni sale el aviso azul (son el chip de referencia y una NVIDIA). Si sale, manda una captura y el diagnóstico: el nombre del chip no es el que esperaba.
- [ ] En GitHub › Issues › New issue sale la plantilla «Mi hardware». Si no sale, crea la etiqueta «hardware» en Issues › Labels.



## Versión 1.5 (arreglos de Monitorización)
- **H8:** en Monitorización marca 3 sensores y el rango «10 min». Ve a Iluminación y vuelve: siguen marcados y el rango es el mismo. Pulsa «Quitar todo», cambia de pantalla y vuelve: sigue vacía.
- **H7:** en la placa base, «Control de ventiladores» ya no enseña Fan #1, #4 ni #7 (los que marcan 0 RPM). Con «Mostrar ocultos» sí salen, atenuados.
- **H9:** «Velocidad del bus» enseña un decimal si lo hay (comparar con CPU-Z: 99,76 MHz).

## Versión 1.6 (revisión general, R1)
- Monitorización: marca 10 o más sensores. Salen todas las líneas. Cambia rápido entre «5 min» y «7 días»: queda el último elegido.
- Con la gráfica en reposo (0 RPM), su control sigue saliendo en Monitorización.
- Ajustes: cambia el tema sin guardar y ve a Inicio: vuelve el que tenías. Guardando, se queda.
- Ajustes → Rendimiento: apunta la RAM del servicio al arrancar y tras varias horas. No debería crecer apenas.
- Ventiladores: cambia de modo y usa «Identificar»: responden como siempre.
- Luces: Arcoíris y Respiración se ven fluidas.

## Versión 1.7 (curvas y luces)
- **Curvas:** en Ventiladores › Curvas crea una. Cambia «Al subir», «Al bajar» y «Margen», sal y vuelve: se conservan.
- Con «Tras 10 s», abre un programa pesado: los ventiladores no se aceleran por un pico corto.
- «Un sensor»: sale la lista de temperaturas y la raya de la gráfica marca la elegida.
- «Nueva mezcla»: elige 2 curvas y ponla en un ventilador. No deja quedarse con 1 ni poner 4.
- Borrar una curva que está en una mezcla: avisa y no la borra.
- «Simular temperatura»: mueve la barra; cambia el texto y los ventiladores no.
- **Luces:** en Iluminación › Por LED, guarda una combinación, cambia los colores y vuelve a cargarla.
- Cierra OpenRGB desde el Administrador de tareas: en menos de un minuto vuelve a abrirse solo.
- «Avisar con las luces» (Ajustes › Avisos) es para problemas de verdad: no hace falta forzarlo.
- **Avanzado:** en una curva propia, «Al subir», «Al bajar», «Margen» y «Simular» están dentro de «Avanzado». Plegado, se lee lo elegido.
- **Deshacer:** pon una curva tuya en un ventilador, bórrala y pulsa «Deshacer» abajo: vuelve la curva y el ventilador la sigue. Lo mismo con una combinación de colores.
- **Modo general:** borra una curva y vuelve a Ventiladores: el desplegable de arriba sigue diciendo el modo.
- **Pestañas:** entra y sal de Ventiladores varias veces: siempre hay una marcada (Ventiladores o Curvas).
- **Mezcla:** elige tarjetas; la gráfica y «Ahora iría al» cambian al momento.

## Versión 1.8 (tus ajustes y la bandeja)
- **Copia:** Ajustes › General › «Guardar copia». Cambia el modo de un ventilador, borra una curva y cambia el color. «Recuperar» con ese archivo: vuelve todo. La bomba sigue protegida.
- «Recuperar» con otro archivo cualquiera (.json): dice que no es una copia y no cambia nada.
- **Bandeja:** pasa el ratón por el icono: procesador, gráfica y bomba. Con las notificaciones apagadas también.
- **Avisos:** siguen saliendo igual (por ejemplo, al parar el servicio desde Servicios de Windows).
- **Al encender el PC (H13):** con un ventilador en una curva, abre Aethervents tras arrancar: en menos de un minuto pone «lo controla Aethervents», no se queda en «bajando al X %».

## Versión 1.9 (acabado)
- **Teclado:** suelta el ratón y muévete con Tab: un marco enseña siempre dónde estás. Espacio pulsa; Esc cierra los paneles de editar ventilador y de luces.
- **Curvas con teclado:** en una curva tuya, llega con Tab a la gráfica: ← → eligen punto, ↑ ↓ cambian la velocidad.
- **Monitorización:** pulsar un sensor sigue poniéndolo y quitándolo de la gráfica, y el lápiz sigue abriendo su editor.
- **Ventana pequeña:** hazla lo más pequeña posible y mira Ajustes e Inicio › Personalizar: no se corta nada.
- **Narrador** (Win + Ctrl + Intro): lee el nombre de cada botón. Se apaga igual.
