# Fase 7: instalador (primera entrega) — diseño corto

**Para qué:** que Aethervents se instale con un asistente normal de Windows, sin copiar carpetas ni dar de alta el servicio a mano, como paso previo a la primera versión estable.

**Decidido por el usuario (14/12/2026):** opción 1, sin firma por ahora (SignPath exige repositorio público; se añade más tarde sin rehacer nada). El resto del diseño propuesto, aprobado.

## Qué se construye

- `installers/Aethervents.iss` (Inno Setup 6, en español). Genera `Aethervents-Setup-<versión>.exe`. La versión sale de `Directory.Build.props`.
- **Páginas:** Bienvenida → Licencia (GPL-3.0) → Compatibilidad y permisos (una sola página: Windows 11, hardware probado, anticheats, qué hace el servicio) → Componentes → Otros programas (solo avisa) → Opciones (inicio con Windows en la bandeja, acceso directo) → Instalación → Comprobación final.
- **Componentes:** Aplicación y servicio (siempre), PawnIO (marcado si no está instalado; si ya está, se reutiliza y no se ofrece), OpenRGB 1.1 portable (marcado).
- **Servicio:** `sc create Aethervents … start= auto`, recuperación tras fallo, arranque al terminar. Los ventiladores empiezan en BIOS (es lo que ya hace el servicio sin `fans.json`).
- **PawnIO:** el instalador oficial (`PawnIO_setup.exe` 2.2.0, GPL con excepción, redistribuible) va dentro y se ejecuta con `-install -silent`. La CI comprueba su SHA-256.
- **OpenRGB:** zip portable 1.1 descargado por la CI y copiado en `{app}\OpenRGB`. La app lo usa si no conoce otra ruta.
- **Desinstalar:** para y borra el servicio (al pararse devuelve los ventiladores a la BIOS), quita el inicio con Windows y pregunta si borrar ajustes y registros. PawnIO no se quita: puede usarlo otro programa; se avisa de dónde quitarlo.
- **CI:** la compilación de siempre genera además el artefacto `Aethervents-Setup`. Una etiqueta `v*` publica una Release de GitHub con el instalador y el zip.

## Approaches

1. **Inno Setup (elegido):** ya estaba en el diseño, asistente con páginas propias en Pascal, se compila en la CI de Windows.
2. WiX/MSI: mejor para empresas, pero páginas propias mucho más costosas; no aporta nada a un usuario doméstico.
3. MSIX: no admite instalar un servicio de Windows con un driver como PawnIO.

## Decisiones mías (a revisar)

- **Sin modo «Solo lectura».** La app lee todo a través del servicio: sin él no muestra nada. El equivalente útil es instalar sin PawnIO (se ven CPU y GPU, no los ventiladores de la placa), que queda como casilla de componente.
- **Sin aviso de actualizaciones por ahora.** Con el repositorio privado, la API de GitHub no deja ver las Releases sin iniciar sesión. Se hará cuando el repositorio sea público.
- **Comprobación final:** servicio en marcha (`sc query`). La conexión del canal y los sensores ya los enseña la app al abrirse.
- La huella SHA-256 de OpenRGB se fija tras la primera descarga en la CI (Codeberg no la publica).
