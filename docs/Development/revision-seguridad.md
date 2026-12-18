# Revisión de seguridad (A5)

**Fecha:** 18/12/2026 · **Versión revisada:** `main` después de la 1.1.1 · **Quién:** revisión del código (no se ha ejecutado nada en el equipo).

Objetivo: buscar «puertas abiertas» por las que un programa malicioso del PC pudiera aprovechar Aethervents. Es importante porque el servicio corre como **SYSTEM** (el usuario con más permisos de Windows), carga un driver y el actualizador ejecuta programas como administrador.

Esto cierra lo más evidente, pero **no sustituye a una revisión externa**.

## Resumen

| # | Hallazgo | Gravedad | Estado |
|---|---|---|---|
| S1 | El instalador lanzaba `sc.exe` y `tasklist` sin ruta: se podían ejecutar como administrador desde Descargas | **Alta** | Arreglado |
| S2 | «Iniciar servicio» lanzaba `sc.exe` como administrador sin ruta | **Media** | Arreglado |
| S3 | La app se fiaba de cualquier canal llamado «Aethervents» | **Media** | Arreglado |
| S4 | Acciones de la CI sin fijar, sin aviso de paquetes con fallos y sin análisis de código | **Media** | Arreglado (falta activar ajustes, ver abajo) |
| S5 | Cualquier usuario o programa del PC puede cambiar ventiladores y luces | Media | Resuelto en 1.2 lo delicado: «No es una bomba» pide permiso de administrador |
| S6 | Cualquier programa puede ocupar las 4 conexiones del canal | Baja | Apuntado |
| S7 | OpenRGB no tiene contraseña | Baja | Apuntado (no depende de nosotros) |
| S8 | Inno Setup se descarga en la CI sin comprobar su huella | Baja | Apuntado |

Ya estaba bien (revisado): huella del actualizador (A1, 1.1.1), permisos de `ProgramData` (A4, 1.1.1), límites del canal, lectura de OpenRGB, validación de curvas y ajustes, protección de la bomba, carpeta de instalación y huellas de PawnIO y OpenRGB.

## Arreglado

### S1. El instalador lanzaba programas sin ruta (Alta)
- **Qué pasaba:** para saber si el servicio estaba en marcha, el instalador ejecutaba `cmd /C sc.exe query …` y `cmd /C tasklist …` **como administrador** y sin ruta completa. `cmd` busca primero en la carpeta actual, que normalmente es **Descargas**. Un virus que dejara un `sc.exe` en Descargas se habría ejecutado como administrador al instalar Aethervents.
- **Arreglo:** siempre `{sys}\sc.exe` y `{sys}\tasklist.exe`, y la carpeta de trabajo es la temporal del instalador. Una prueba revisa el instalador para que no vuelva a pasar.

### S2. «Iniciar servicio» (Media)
- **Qué pasaba:** el botón lanzaba `sc.exe` con permiso de administrador sin ruta completa. El riesgo era el mismo, aunque menor: Windows pide permiso, pero el usuario lo aceptaría pensando que es Aethervents.
- **Arreglo:** siempre `C:\Windows\System32\sc.exe`.

### S3. La app se fiaba de cualquier canal (Media)
- **Qué pasaba:** si el servicio está parado, cualquier programa puede crear un canal con el mismo nombre. La app se conectaría y mostraría lo que ese programa quisiera: por ejemplo, temperaturas bajas para que no salten los avisos.
- **Arreglo:** la app comprueba quién creó el canal. Solo lo usa si es SYSTEM o el grupo Administradores, que es lo que pasa con el servicio de verdad. El servicio ya se protegía del caso contrario (no arranca si otro se le adelanta con el nombre).

### S4. CI y dependencias (Media)
- Acciones de GitHub **fijadas a una versión exacta** (su huella de commit), para que nadie pueda cambiar lo que ejecuta la CI.
- La CI **falla si algún paquete NuGet tiene un fallo de seguridad conocido**, también los indirectos.
- **Dependabot** (`.github/dependabot.yml`): abre un aviso cuando hay versiones nuevas de los paquetes y de las acciones.
- **CodeQL** (`.github/workflows/codeql.yml`): análisis automático del código en busca de fallos. Corre en cada cambio de `main` y cada lunes. Los resultados salen en la pestaña *Security*.

## Pendiente

### S5. Cualquiera puede cambiar ventiladores y luces (Media, A3) · resuelto lo delicado en 1.2
- **Qué pasaba:** el canal deja escribir a cualquier usuario que haya iniciado sesión, y a cualquier programa que ejecute. Lo peor era desbloquear una bomba («No es una bomba»), la única orden que quita una protección.
- **Hecho (opción 2):** el servicio solo acepta «No es una bomba» de un administrador con permisos elevados (`IpcPermissions`, `IpcCallerIdentity`). Si la app no los tiene, se abre otra copia con el aviso de Windows (`Aethervents.exe --no-es-bomba <id>`), que muestra la confirmación, manda la orden y se cierra. La confirmación está en esa copia, así que un programa que la abra no se salta el aviso. La app se conecta con nivel *Identification*: el servicio puede ver quién es, pero no actuar en su nombre.
- **«Todo a la BIOS» no pide permiso:** devolver los ventiladores a la BIOS es el botón de seguridad, no quita ninguna protección y no debe tener pasos de más.
- **Sigue igual:** cambiar modos, curvas y luces. Lo peor que puede hacer un programa malicioso es ruido, luces cambiadas o ventiladores al mínimo seguro. Si algún día se quiere más, la opción 3 (en Ajustes, «Solo los administradores pueden cambiar ventiladores y luces») encaja con lo hecho.

### S6. Ocupar las conexiones del canal (Baja)
Un programa puede abrir las 4 conexiones a la vez y reconectar sin parar. La app no podría hablar con el servicio, pero los ventiladores siguen funcionando con sus curvas y protecciones. Se puede mejorar con más conexiones y un límite por proceso.

### S7. OpenRGB sin contraseña (Baja)
OpenRGB escucha en `127.0.0.1:6742` y cualquier programa del PC puede cambiar las luces con él. Es como funciona OpenRGB y no lo podemos cambiar. Lo que sí está bien: el servicio limita el tamaño de lo que lee de OpenRGB y lo comprueba, así que un OpenRGB falso no puede tumbarlo ni engañarlo para hacer otra cosa.

### S8. Inno Setup en la CI (Baja)
La CI instala Inno Setup con Chocolatey sin comprobar su huella, como sí se hace con PawnIO y OpenRGB. Se puede fijar la versión y comprobar la huella.

## Lo que tienes que activar tú en GitHub

Yo no puedo cambiar los ajustes del repositorio. En **Settings**:

1. **Code security** > activa **Private vulnerability reporting**. Así quien encuentre un fallo te lo cuenta en privado y no en un issue público.
2. **Code security** > activa **Dependabot alerts** y **Dependabot security updates**.
3. **Branches** > **Add branch ruleset** sobre `main`: bloquear borrado y «force push». Si añades «exigir que pase la CI», tendremos que trabajar con pull requests.
4. Activa la **verificación en dos pasos** en tu cuenta de GitHub (también la pide SignPath).
