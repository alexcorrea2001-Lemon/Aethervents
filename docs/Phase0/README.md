# Fase 0: prototipos y validación

La Fase 0 comprueba en el equipo de referencia que la base técnica funciona antes de escribir código de producto. Todo lo que falle se recorta del alcance de la v1.0; no se promete.

| # | Prueba | Herramienta | Resultado |
| --- | --- | --- | --- |
| 1 | RAM de un proceso mínimo con lectura cada 1 s | `SensorProbe ram` | Superada: 22,4 MB estables en 60 min (optimizado con recorte) |
| 2 | Sensores de CPU, placa y GPU correctos | `SensorProbe sensores` + HWiNFO | Hecho; falta contrastar con HWiNFO |
| 3 | Chip Super I/O y control de un ventilador | `SensorProbe ventilador` | Superada: control y devolución a la BIOS |
| 4 | OpenRGB detecta la placa y la GPU | OpenRGB | Superada: ambos detectados y cambian de color |
| 5 | Licencias de PawnIO y LibreHardwareMonitor | Revisión | Hecho (ver abajo) |

## Preparación

1. **Cierra el software de control del fabricante** durante las pruebas: Armoury Crate, Gigabyte Control Center, RGB Fusion, Aorus Engine, iCUE y cualquier OpenRGB o Fan Control abierto. Compiten por el mismo hardware.
2. **Instala PawnIO** desde su web oficial, [pawnio.eu](https://pawnio.eu). Sin él no se puede leer ni controlar la placa base.
3. **Descarga `SensorProbe.exe`**: en GitHub, pestaña **Actions** → «Fase 0 - SensorProbe» → la última ejecución en verde → artefacto `SensorProbe-win-x64`. Descomprímelo en una carpeta, por ejemplo `C:\Aethervents-Fase0`.
4. Abre **Terminal como administrador** en esa carpeta. El ejecutable no está firmado, así que Windows puede mostrar un aviso de SmartScreen («Más información» → «Ejecutar de todas formas»).

Cada orden guarda un informe `fase0-*.txt` en la misma carpeta. Esos archivos son lo que hay que devolver.

## Prueba 2: sensores

```powershell
.\SensorProbe.exe sensores
```

Comprueba en el informe:

- La línea «Chip Super I/O detectado». Debe aparecer un chip Nuvoton.
- Que las temperaturas de CPU, placa y GPU tienen valores razonables.
- Compara 4 o 5 valores (temperatura de CPU Package, temperatura de GPU, RPM del ventilador de CPU, voltaje Vcore) con **HWiNFO** abierto a la vez. Apunta cualquier diferencia grande.

## Prueba 1: memoria

```powershell
.\SensorProbe.exe ram 10
```

Tarda 10 minutos. No uses el PC para tareas pesadas mientras corre. El informe da el valor final de *Private Working Set* y si queda por debajo de 50 MB. Es un proceso mínimo: el servicio real añadirá algo más.

## Prueba 3: ventilador

Primero lista los canales sin tocar nada:

```powershell
.\SensorProbe.exe ventilador
```

Elige un **ventilador de caja** (no el de la CPU para la primera prueba) y lánzalo al 100 % durante 15 segundos:

```powershell
.\SensorProbe.exe ventilador <canal> 100 15
```

Pide escribir `SI` antes de empezar. Límites de seguridad del prototipo: nunca por debajo del 40 % y como máximo 60 segundos. Al terminar, o si pulsas Ctrl+C, devuelve el control a la BIOS.

Comprueba que:

- Las RPM suben mientras dura la prueba (lo verás en el informe segundo a segundo).
- Al final vuelven a su valor normal. **Si el ventilador se queda acelerado, reinicia el PC**: la BIOS recupera el control al arrancar.

## Prueba 4: OpenRGB

1. Descarga la última versión estable de [OpenRGB](https://openrgb.org).
2. Ejecútalo **como administrador** con el software del fabricante cerrado.
3. Anota qué dispositivos aparecen en la pestaña Devices (placa ASUS Aura, GPU Gigabyte).
4. Para cada uno, prueba a poner un color estático (por ejemplo rojo) y pulsa **Apply**. Anota si cambia la luz real.
5. Haz una captura de la lista de dispositivos.

No uses la opción de guardar en el dispositivo (*Save to device*) durante la prueba.

## Prueba 5: licencias (revisada)

- **PawnIO:** licencia GNU GPL con una excepción que permite combinarlo con módulos independientes que solo se comunican con él a través de su interfaz de control de dispositivo. Aethervents lo usa así, mediante LibreHardwareMonitor, y lo instala como componente aparte: compatible con GPL-3.0. Fuente: [repositorio de PawnIO](https://github.com/namazso/PawnIO).
- **LibreHardwareMonitor:** MPL 2.0. La MPL 2.0 es compatible con la GPL por su cláusula de licencias secundarias, salvo que el código se marque como «Incompatible With Secondary Licenses». Pendiente de confirmar que no lleva esa marca.

## Qué devolver

- Los informes `fase0-sensores-*.txt`, `fase0-ram-*.txt` y `fase0-ventilador-*.txt`.
- Notas de la comparación con HWiNFO.
- La captura y las notas de OpenRGB.

Resultados detallados: [resultados.md](resultados.md).
