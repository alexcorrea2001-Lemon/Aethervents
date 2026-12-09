# Fase 0: resultados

Pruebas del 9 de diciembre de 2026 en el equipo de referencia, con `SensorProbe` sobre LibreHardwareMonitorLib 0.9.6 y PawnIO. Windows 11 compilación 26300, .NET 10.0.15.

## Equipo detectado

| Componente | Modelo detectado |
| --- | --- |
| CPU | Intel Core i5-12600KF |
| Placa base | ASUS TUF GAMING B660-PLUS WIFI D4 |
| Chip Super I/O | Nuvoton NCT6798D |
| GPU | NVIDIA GeForce RTX 3070 |
| RAM | 4 × 8 GB Corsair Vengeance LPX DDR4-3200 |
| Discos | Crucial P3 2 TB, Crucial P5 Plus 2 TB, Samsung 970 EVO Plus 1 TB |

## Prueba 2: sensores (superada con reservas)

- El chip Super I/O se detecta: **Nuvoton NCT6798D**, como se esperaba.
- CPU: temperaturas por núcleo, CPU Package, consumo, frecuencias y carga. Valores coherentes en reposo (36 °C de Package, 18 W).
- GPU: temperatura del núcleo y del punto caliente, consumo, carga, memoria y los dos ventiladores. Los ventiladores leen 0 RPM en reposo por el modo semipasivo, y LibreHardwareMonitor los marca como controlables.
- Discos NVMe: temperatura, vida útil y actividad.
- **Lecturas inválidas en la placa:** `Temperature #4` (7 °C) y `Temperature #5` (−12 °C) son entradas sin sonda conectada. La aplicación debe descartar valores fuera de rango y permitir ocultar sensores.
- **Nombres genéricos:** la mayoría de voltajes y temperaturas de la placa no tienen nombre (`Voltage #2`, `Temperature #1`). Hará falta una tabla de nombres propia para esta placa.
- Pendiente: contrastar 4 o 5 valores con HWiNFO.

## Prueba 3: ventiladores (superada)

El chip expone 7 canales, todos controlables. Cada canal de control comparte número con su lectura de RPM.

| Canal | Control | RPM | Observación |
| --- | --- | --- | --- |
| 0 | 31 % | 0 | Sin ventilador conectado o sin tacómetro |
| 1 | 31 % | 858 | Gira |
| 2 | 60 % | 896 | Gira; perfil distinto en la BIOS |
| 3 | 31 % | 0 | Sin ventilador conectado o sin tacómetro |
| 4 | 31 % | 614 | Gira |
| 5 | 28 % | 4091 | Bomba de la AIO: coincide con sus 4200 RPM ± 10 % nominales y no responde a la señal de control |
| 6 | 100 % | 0 | Al 100 % sin lectura: probable cabezal AIO_PUMP vacío (la BIOS lo deja al 100 %) |

El equipo tiene refrigeración líquida AIO, así que los canales 5 y 6 se tratan como bomba: no se prueban, y SensorProbe bloquea cualquier canal con más de 2500 RPM o al 100 % sin lectura. **Prueba de control del canal 4 (superada).** Al 100 % durante 15 s pasó de 595 a unas 1700 RPM en 3 segundos y se mantuvo estable. Al devolver el control, el modo volvió a `Default` y a los 3 s ya bajaba (806 RPM). El resto de canales, incluida la bomba (unas 4070 RPM), no cambió. Escribir en el NCT6798D con PawnIO funciona y la devolución a la BIOS también.

**Canal 4 = ventiladores de la caja:** en la prueba aceleraron los ventiladores de la caja; ni la GPU ni la AIO cambiaron. Falta identificar el cabezal físico de los demás canales, y confirmar el canal 6. La AIO es una MSI MAG CoreLiquid P240: bomba de 4200 RPM ± 10 %, dos ventiladores PWM de 120 mm (500 a 2000 RPM), sin conexión USB.

**Regla para la bomba:** su velocidad no se controla. Aethervents solo la monitoriza y avisa si baja de unas 3000 RPM o deja de leerse.

## Prueba 1: memoria (superada: 22,4 MB estables en 60 minutos)

| Métrica | Modo completo | Modo mínimo (CPU, GPU y placa) |
| --- | --- | --- |
| Private Working Set | 65,8 MB | 65,0 MB |
| Working Set | 112,9 MB | 106,3 MB |
| Private Bytes | 70,7 MB | 69,2 MB |
| Montón administrado (GC) | 10 a 18 MB | 2 a 12 MB |
| Duración media de cada lectura | unos 400 ms (estimado) | 245 ms (p95 257 ms, máximo 748 ms) |

- El objetivo de 50 MB no se cumple en modo completo: 65,8 MB, un 32 % por encima.
- La memoria administrada es pequeña. La mayor parte corresponde al runtime de .NET, al código cargado y a las bibliotecas nativas.
- Cada lectura de sensores tardaba unos 400 ms, así que el informe muestra 7 marcas en lugar de 10. Era un fallo del prototipo, ya corregido.
- Quitar discos y módulos de memoria apenas cambia la memoria (0,8 MB), pero reduce la lectura de unos 400 a 245 ms.
- Conclusión: unos 65 MB es el suelo de .NET más LibreHardwareMonitor en este prototipo sin optimizar. Los 50 MB no se alcanzan sin optimización.
- Cada lectura de 245 ms con intervalo de 1 s ocupa una cuarta parte del tiempo. Conviene un intervalo por defecto de 2 s y medir el uso de CPU.
- Referencia: Fan Control, con el mismo motor y su interfaz, ocupa unos 42 MB en el mismo equipo.

### Variante optimizada (modo mínimo)

Código precompilado (ReadyToRun), recolector de basura no concurrente y mensajes de error reducidos. El informe pone «Compilación: JIT» porque el JIT sigue disponible; el código del programa llega ya precompilado.

| Métrica (minuto 10) | Normal | Optimizada | Optimizada + recorte |
| --- | --- | --- | --- |
| Private Working Set | 65,0 MB | 52,6 MB | 20,0 MB |
| Working Set | 106,3 MB | 96,2 MB | 34,1 MB |
| Private Bytes (memoria reservada) | 69,2 MB | 59,5 MB | 58,3 MB |
| Lectura de sensores (media) | 245 ms | 241 ms | 259 ms |

- La optimización sola baja un 19 %, a 52,6 MB: cerca del objetivo, pero no basta.
- El recorte libera una vez, tras el primer minuto, las páginas que solo se usaron al arrancar. Después la memoria vuelve a subir despacio: 9,5 MB en el minuto 2, 17,7 MB en el 4 y 20,0 MB en el 10.
- La memoria reservada no cambia (unos 58 MB): el recorte no libera memoria del programa, solo saca de la RAM física lo que no se usa. Es lo que mide el objetivo (Private Working Set) y es la técnica habitual en aplicaciones de bandeja.
- **Decisión:** el servicio usa la variante optimizada y recorta la memoria tras arrancar. El objetivo de menos de 50 MB se mantiene.
- **Prueba de 60 minutos (superada, sin fuga):** tras el recorte la memoria sube de 9,4 MB (minuto 2) a 19,5 MB (minuto 10) y a 22,8 MB (minuto 37). Desde el minuto 36 hasta el 60 oscila entre 22,4 y 22,8 MB al ritmo de los ciclos del recolector, sin tendencia. La memoria reservada (Private Bytes) también se estabiliza en 60,5 a 61,3 MB. Valor final: 22,4 MB; lectura media de sensores: 243 ms.

## Prueba 4: OpenRGB (superada)

OpenRGB detecta los dos dispositivos con su modelo exacto y cambia el color real de ambos:

| Dispositivo | Nombre en OpenRGB | Detectado | Cambia el color |
| --- | --- | --- | --- |
| GPU | Gigabyte GeForce RTX 3070 Eagle OC LHR V2 | Sí | Sí |
| Placa base | ASUS TUF GAMING B660-PLUS WIFI D4 | Sí | Sí |

- El RGB de la GPU entra en la v1.0, según la regla de alcance de la especificación.
- El promotor ya usa OpenRGB a diario. Aethervents debe convivir con una instalación existente: conectarse a su servidor SDK si ya está en marcha, en lugar de arrancar una segunda instancia que compita por los mismos dispositivos.

## Conclusión de la Fase 0

La base técnica funciona en el equipo de referencia: sensores, control de ventiladores con devolución a la BIOS, memoria por debajo del objetivo y RGB de placa y GPU. Queda como tarea menor contrastar 4 o 5 lecturas con HWiNFO.
