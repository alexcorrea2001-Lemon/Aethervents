# Contribuir a Aethervents

El proyecto está en fase de planificación, así que por ahora la forma más útil de ayudar es con ideas, informes de compatibilidad y revisión de la documentación.

## Antes de empezar

- Abre una incidencia (issue) antes de preparar un cambio grande, para acordar el enfoque.
- Las contribuciones se aceptan bajo la licencia GPL-3.0 del proyecto.
- No se incorpora código de terceros sin verificar antes su licencia y su compatibilidad con GPL-3.0.

## Informes de compatibilidad

Si pruebas hardware, indica en la incidencia:

- Modelo exacto de la placa base, CPU y GPU.
- Versión de Windows 11.
- Qué funciona (sensores, control de ventiladores, RGB) y qué no.
- Si tienes instalado otro software de control (Armoury Crate, iCUE, Gigabyte Control Center, RGB Fusion, HWiNFO u OpenRGB).

## Seguridad del hardware

Los cambios que escriben en hardware (velocidades de ventiladores, bombas, buses SMBus o I2C) deben validar los límites del dispositivo y mantener un estado seguro de recuperación. La seguridad del hardware tiene prioridad sobre las funciones.
