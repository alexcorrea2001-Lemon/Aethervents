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

## Prueba 3: ventiladores (inventario hecho, prueba de control pendiente)

El chip expone 7 canales, todos controlables. Cada canal de control comparte número con su lectura de RPM.

| Canal | Control | RPM | Observación |
| --- | --- | --- | --- |
| 0 | 31 % | 0 | Sin ventilador conectado o sin tacómetro |
| 1 | 31 % | 858 | Gira |
| 2 | 60 % | 896 | Gira; perfil distinto en la BIOS |
| 3 | 31 % | 0 | Sin ventilador conectado o sin tacómetro |
| 4 | 31 % | 614 | Gira |
| 5 | 28 % | 4091 | RPM muy altas: probable bomba de la refrigeración líquida |
| 6 | 100 % | 0 | Al 100 % sin lectura: probable cabezal de bomba sin tacómetro |

El equipo tiene refrigeración líquida AIO, así que los canales 5 y 6 se tratan como bomba: no se prueban, y SensorProbe bloquea cualquier canal con más de 2500 RPM o al 100 % sin lectura. Falta identificar qué cabezal físico (CPU_FAN, CPU_OPT, AIO_PUMP, CHA_FAN) es cada canal, y la marca y el modelo de la AIO.

## Prueba 1: memoria (fuera del objetivo)

| Métrica | Valor estable |
| --- | --- |
| Private Working Set | 65,8 MB |
| Working Set | 112,9 MB |
| Private Bytes | 70,7 MB |
| Montón administrado (GC) | 10 a 18 MB |

- El objetivo de 50 MB no se cumple en modo completo: 65,8 MB, un 32 % por encima.
- La memoria administrada es pequeña. La mayor parte corresponde al runtime de .NET, al código cargado y a las bibliotecas nativas.
- Cada lectura de sensores tardaba unos 400 ms, así que el informe muestra 7 marcas en lugar de 10. Era un fallo del prototipo, ya corregido.
- Siguiente medición: `SensorProbe ram 10 minimo`, solo con CPU, GPU y placa base, para saber cuánto cuestan los discos y los módulos de memoria.

## Prueba 4: OpenRGB

Pendiente.
