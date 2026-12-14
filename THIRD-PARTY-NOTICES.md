# Avisos de terceros

Dependencias previstas y su licencia. No se incorpora ningún código sin verificar antes sus requisitos y su compatibilidad con GPL-3.0. Esta lista se actualiza cuando se integre cada componente.

| Componente | Licencia | Uso previsto | Estado |
| --- | --- | --- | --- |
| LibreHardwareMonitor (LibreHardwareMonitorLib 0.9.6) | MPL 2.0 | Lectura de sensores en el servicio (Fase 2); control de la placa en la Fase 3 | Integrado. Compatible con GPL-3.0: sus archivos no llevan el aviso «Incompatible With Secondary Licenses» (MPL 2.0, sección 3.3). Se distribuye sin modificar; su código fuente está en github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| OpenRGB 1.1 | GPL-2.0 | Proceso aparte controlado mediante su SDK de red | No se enlaza con el código de Aethervents. El instalador incluye su versión portable sin modificar, en `OpenRGB\`; código fuente en codeberg.org/OpenRGB/OpenRGB |
| PawnIO 2.2.0 | GPL con excepción para módulos que solo hablan con él por IOCTL | Driver de acceso al hardware (lo usa LibreHardwareMonitor) | El instalador incluye su instalador oficial sin modificar (`PawnIO_setup.exe`, huella SHA-256 comprobada en la CI) y lo ejecuta con permiso del usuario. Código fuente en github.com/namazso/PawnIO |
