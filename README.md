# Aethervents

**Controla los ventiladores, las luces y la temperatura de tu PC desde un solo programa.**

Aethervents es gratuito, de código abierto (GPL-3.0), sin anuncios, sin suscripciones y sin telemetría. Funciona en Windows 11.

> **Versión 1.9.0.** [Descárgala en Releases](../../releases/latest).

![Pantalla de inicio de Aethervents](docs/images/inicio.png)

## ¿Qué hace?

### Ver cómo va tu PC
- Temperatura, uso y velocidad del procesador, la gráfica, la memoria, los discos y la placa base.
- Una pantalla de **Inicio** que puedes personalizar: elige qué tarjetas quieres ver y en qué orden.
- **Gráficas** de los últimos minutos, de la última hora, del último día o de **la última semana**. Pasa el ratón por encima y verás cuándo fue y el valor exacto de cada línea.
- **Exportar** lo que ves en la gráfica a un archivo que abre Excel.
- Un punto de color en cada temperatura (verde, amarillo o rojo) para saber de un vistazo si todo va bien.

![Monitorización: todos los sensores del PC](docs/images/monitorizacion.png)

### Controlar los ventiladores
- Ajusta cada ventilador a mano, o crea **curvas** que suben o bajan la velocidad según la temperatura. Hay curvas de serie y puedes crear, duplicar y editar las tuyas.
- Puedes **unir** dos ventiladores para manejarlos con un solo control.
- Botón **Identificar**: pone el ventilador al máximo 10 segundos para que veas o escuches cuál es.
- Botón **Todo a la BIOS**: devuelve el control de todos los ventiladores a tu placa base.
- Los conectores vacíos aparecen como «Sin ventilador» y no molestan.

![Ventiladores: cada uno con su curva](docs/images/ventiladores.png)

![Editor de curvas](docs/images/curvas.png)

### Cambiar las luces RGB
- Elige color, brillo y efecto para cada dispositivo compatible, o cambia todos a la vez.
- Las luces pueden **reaccionar a la temperatura**: por ejemplo, verde cuando está fresco y rojo cuando se calienta.
- Si tienes abierto otro programa de luces (Armoury Crate, RGB Fusion…), Aethervents te avisa de que pueden pelearse.
- OpenRGB, que mueve las luces por debajo, trabaja oculto: no abre ventanas ni añade iconos.

![Iluminación: todos los dispositivos](docs/images/iluminacion.png)

![Luces que cambian de color con la temperatura](docs/images/iluminacion-dispositivo.png)

### Avisos
Aethervents te avisa con una notificación de Windows si:
- el procesador pasa de 90 °C o la gráfica de 85 °C;
- un ventilador se para cuando debería estar girando;
- la bomba de tu refrigeración líquida va demasiado lenta;
- el servicio de Aethervents se ha detenido.

Si el problema sigue, el aviso se repite cada 10 minutos.

### Seguridad para tu equipo
- **La bomba de la refrigeración líquida está protegida**: Aethervents no deja bajarla de velocidad por error.
- Si desinstalas el programa, los ventiladores vuelven a la BIOS.
- Si Aethervents detecta algo como bomba y no lo es, puedes decírselo con el botón **«No es una bomba»**. Como quita una protección, Windows te pedirá permiso de administrador.

### Cómodo de usar
- Se queda en la **bandeja del sistema** (junto al reloj) y consume muy poco: unos 30 MB de memoria con la ventana cerrada.
- **Tema oscuro o claro** y el color que más te guste.
- Puede **iniciarse con Windows** en la bandeja.
- Al pasar el ratón por el **icono de la bandeja** ves las temperaturas y la bomba.
- Se puede usar **solo con el teclado** y con el Narrador de Windows.
- **Copia de tus ajustes:** guarda en un archivo tus curvas, modos, luces y nombres, y recupéralos cuando quieras.
- **Se actualiza solo**: en Ajustes pulsa «Buscar actualizaciones» y, si hay una versión nueva, se descarga e instala desde la propia app.
- Si el servicio de Aethervents se detiene, la app te avisa y el botón **«Iniciar servicio»** lo pone otra vez en marcha.

## Cómo instalarlo

1. Entra en [Releases](../../releases/latest) y descarga **`Aethervents-Setup-….exe`**.
2. Ábrelo y sigue el asistente. Te explica qué se instala y te pide permiso para ello.
3. Al abrirlo, Windows puede mostrar el aviso azul **«Windows protegió su PC»**. Es normal: el instalador todavía no tiene firma digital. Pulsa **«Más información»** y después **«Ejecutar de todas formas»**.
4. Al terminar, busca **Aethervents** en el menú Inicio.

Ocupa unos **65 MB** y la descarga pesa unos **23 MB**. Usa **.NET 10** de Microsoft (lo mismo que muchas otras apps): si no lo tienes, el instalador lo descarga e instala solo, una única vez.

¿Prefieres no instalar nada? También hay una **versión portable** (`Aethervents-portable-win-x64.zip`). Necesita tener instalado el [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).

Para desinstalarlo: *Configuración > Aplicaciones*. Te preguntará si quieres borrar también tus ajustes.

## ¿Funcionará con mi PC?

Aethervents se ha probado a fondo en este equipo:

| Componente | Modelo |
| --- | --- |
| Procesador | Intel de 12.ª generación |
| Placa base | ASUS TUF Gaming B660-Plus WiFi D4 |
| Gráfica | Gigabyte GeForce RTX 3070 Eagle OC |
| Refrigeración líquida | MSI MAG CoreLiquid P240 |

La versión 1.1 también intenta funcionar con **otras placas base, gráficas AMD y otras refrigeraciones líquidas**, pero todavía no está probado. Lo que no se ha podido comprobar aparece marcado como **«No probado»**. Si te funciona (o no), cuéntanoslo en [Issues](../../issues): nos ayuda mucho.

La lista detallada está en [`docs/Compatibility`](docs/Compatibility/README.md).

## Preguntas frecuentes

**¿Es seguro?**
El código es público y cualquiera puede revisarlo. Para leer los sensores usa el controlador PawnIO, y para las luces, el programa OpenRGB. Ambos se instalan con tu permiso.

**¿Funciona con mis juegos?**
Algunos juegos con antitrampas muy estrictos pueden quejarse de programas que leen sensores. Si te pasa, cierra Aethervents antes de jugar.

**¿Por qué pide permisos de administrador?**
Para hablar con los ventiladores y los sensores hace falta un servicio de Windows con permisos elevados. La ventana del programa no necesita ser administrador.

**¿Recoge mis datos?**
No. Sin telemetría, sin cuentas y sin anuncios. Lo único que hace con internet es comprobar si hay una versión nueva.

**Algo no va bien, ¿qué hago?**
En *Ajustes > Rendimiento* pulsa **«Copiar diagnóstico»** y pégalo al abrir un [Issue](../../issues). No incluye tu nombre de usuario.

## Para quien quiera colaborar

Aethervents está hecho con C# y .NET 10 (WPF), con un servicio de Windows para el hardware, LibreHardwareMonitor para los sensores y OpenRGB para las luces.

```text
src/          código fuente (Core, Service, UI)
tests/        pruebas unitarias
docs/         documentación y matriz de compatibilidad
installers/   instalador (Inno Setup)
```

Para compilar necesitas el SDK de .NET 10 en Windows:

```powershell
dotnet build Aethervents.sln
dotnet test Aethervents.sln
```

Cada cambio en `main` se compila, se prueba y se publica como pre-release «ultima» en Releases. Más detalles en [`docs/Architecture`](docs/Architecture/README.md), [`docs/Development/pendientes.md`](docs/Development/pendientes.md) y [`CONTRIBUTING.md`](CONTRIBUTING.md). Para avisar de una vulnerabilidad, mira [`SECURITY.md`](SECURITY.md).

## Code signing policy

**Status: application pending.** Releases are not signed yet. Once the project is accepted: free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

**Team roles**

| Role | Member |
| --- | --- |
| Authors (committers) | [@alexcorrea2001-Lemon](https://github.com/alexcorrea2001-Lemon) |
| Reviewers | [@alexcorrea2001-Lemon](https://github.com/alexcorrea2001-Lemon) |
| Approvers (each signing request) | [@alexcorrea2001-Lemon](https://github.com/alexcorrea2001-Lemon) |

**Privacy policy**

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. It has no telemetry. It contacts GitHub only when you check for updates, and the installer downloads .NET from Microsoft if your PC does not have it.

## Licencia

Aethervents se distribuye bajo la licencia [GPL-3.0](LICENSE). Las dependencias de terceros y sus licencias están en [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
