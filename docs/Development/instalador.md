# Diseño del asistente de instalación

> **Estado (14/12/2026):** primera versión hecha en `installers/Aethervents.iss` y generada por la CI (pre-release «ultima» de GitHub), **sin firmar** y **sin probar en el equipo**. Cambios respecto a este diseño: no hay modo «Solo lectura» (sin servicio la app no muestra nada; el equivalente es desmarcar PawnIO), compatibilidad y permisos van en una sola página, «Otros programas» solo sale si hay alguno abierto, y la comprobación final mira que el servicio quede en marcha. Una etiqueta `v*` publica una Release de GitHub con el instalador y la versión portable.

Instalador de Inno Setup que guía al usuario paso a paso. Nunca activa el control del hardware por su cuenta: el control de ventiladores empieza desactivado hasta que el usuario lo configura en la aplicación.

## Páginas del asistente

| # | Página | Contenido |
| --- | --- | --- |
| 1 | Bienvenida | Qué es Aethervents, que es gratuito y bajo GPL-3.0 |
| 2 | Licencia | Texto de la GPL-3.0 |
| 3 | Compatibilidad | Windows 11 obligatorio. Lista del hardware probado y aviso de que el resto es «no probado». Aviso sobre posibles conflictos con anticheats |
| 4 | Modo de instalación | **Completo** (servicio y driver, permite controlar ventiladores y RGB) o **Solo lectura** (sin servicio ni permisos elevados) |
| 5 | Permisos (solo modo completo) | Qué hace el servicio, por qué necesita privilegios y qué driver se instala. Casilla de aceptación explícita |
| 6 | Otros programas | Detecta Fan Control, OpenRGB, Armoury Crate, Gigabyte Control Center, RGB Fusion, iCUE y HWiNFO. Explica que compiten por el mismo hardware y recomienda cerrarlos |
| 7 | Componentes | Servicio y PawnIO (modo completo). OpenRGB solo si se activa el RGB |
| 8 | Opciones | Iniciar con Windows en la bandeja. Acceso directo en el escritorio |
| 9 | Instalación | Copia de archivos, alta del servicio, permisos de carpetas |
| 10 | Comprobación final | Servicio en ejecución, canal IPC que responde, driver cargado y un sensor leído. Si algo falla, lo explica y deja el control de ventiladores desactivado |

## Acciones técnicas

- **Carpeta:** `C:\Program Files\Aethervents\` con `Aplicacion\` y `Servicio\`. Al instalar se borran antes (`[InstallDelete]`): hasta la 1.2 llevaban .NET dentro.
- **.NET (desde la 1.3, E1):** app y servicio usan el .NET Desktop Runtime 10 de Windows. Si falta, el instalador lo descarga de Microsoft (con barra de progreso, o sin ventana al actualizar desde la app), comprueba su SHA-256 y lo instala con `/install /quiet /norestart`. La CI toma la última versión 10.0 de la lista oficial, comprueba su SHA-512 y pasa la dirección y la SHA-256 al instalador (`/DRuntimeUrl`, `/DRuntimeSha256`). No se desinstala con Aethervents: lo pueden usar otras apps.
- **Servicio:** `sc.exe create Aethervents binPath= "...\Servicio\Aethervents.Service.exe" start= auto` con recuperación automática tras un fallo (`sc.exe failure`).
- **Permisos:** `%ProgramData%\Aethervents` solo escribible por administradores y SYSTEM.
- **PawnIO:** se instala desde su instalador oficial, con consentimiento. Si ya está instalado (por ejemplo, por Fan Control), se reutiliza.
- **OpenRGB:** copia propia dentro de la carpeta de Aethervents. Si el usuario ya tiene un servidor SDK de OpenRGB en marcha, la aplicación se conecta a él en lugar de arrancar otro.
- **Firma:** instalador y ejecutables firmados con SignPath Foundation.

## Desinstalación

1. Detiene y elimina el servicio. La placa devuelve el control de los ventiladores a la BIOS.
2. Quita la entrada de inicio con Windows.
3. Pregunta si desinstalar PawnIO (puede usarlo otro programa, como Fan Control).
4. Pregunta si borrar los ajustes y registros.

## Pendiente

- Mecanismo de actualización (aviso de versión nueva): espera a que el repositorio sea público, porque la API de GitHub no enseña las Releases de un repositorio privado sin iniciar sesión.
- Firma con SignPath Foundation: exige repositorio público y solicitud del autor.
- [x] Permisos de `%ProgramData%\Aethervents` solo para administradores y SYSTEM: desde la 1.1.1 los pone el propio servicio al arrancar (`ServiceFolderSecurity`), porque Inno Setup no quita los heredados.
- [x] Licencia de PawnIO: GPL con excepción; se incluye su instalador oficial sin modificar.
