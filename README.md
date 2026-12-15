# Aethervents

**Advanced Cooling & RGB Control**

Aethervents será una aplicación gratuita para Windows 11 que unifica el control de ventiladores, la iluminación RGB y la monitorización del hardware del PC.

> **Estado: Fase 7 (lanzamiento), primera entrega.** Instalador de Inno Setup sin firmar (pre-release «ultima» de GitHub), con el servicio, PawnIO y OpenRGB incluidos; ver [instalador](docs/Development/instalador.md) y la [lista de pruebas](docs/Development/lista-de-pruebas.md). Fase 6: consumo medido (unos 28 MB con la ventana cerrada) y «Copiar diagnóstico». Antes: monitorización (Inicio y Monitorización con vistas Resumen y Detalle), control de ventiladores con curvas propias y protecciones, e iluminación a través de OpenRGB (modos Apagada, Estático, Respiración, Arcoíris, Temperatura y efectos del propio dispositivo, ajuste completo por dispositivo con «Aplicar a todos», rueda de color, aviso de otros programas de luces y perfil de OpenRGB al dejar de controlar). La Fase 5 (perfiles) se hizo y se descartó. Fases anteriores: [resultados de la Fase 0](docs/Phase0/resultados.md).

## Pilares

1. **Que funcione:** la fiabilidad y la seguridad del hardware pesan más que el número de funciones.
2. **Que sea fácil de entender:** opciones explicadas y interfaz intuitiva.
3. **Que sea fácil de instalar:** asistente de instalación paso a paso.
4. **Que sea configurable:** apartado de Ajustes para comportamiento y apariencia.
5. **Que consuma pocos recursos:** objetivo de menos de 50 MB de RAM con la ventana cerrada (definición de la medición en la especificación).
6. **Que sea gratuita:** sin anuncios, suscripciones ni telemetría obligatoria.
7. **Que pueda crecer:** arquitectura modular.

## Alcance de la v1.0

La v1.0 solo promete compatibilidad con el hardware de referencia del proyecto. Cualquier otro hardware se marca como «no probado».

| Componente | Modelo |
| --- | --- |
| CPU | Intel de 12.ª generación |
| Placa base | ASUS TUF Gaming B660-Plus WiFi D4 |
| GPU | Gigabyte GeForce RTX 3070 Eagle OC 8G Rev 2.0 |
| RAM | 32 GB DDR4 sin iluminación |

La matriz de compatibilidad detallada está en [`docs/Compatibility`](docs/Compatibility/README.md).

## Decisiones técnicas

- Interfaz: WPF sobre .NET 10.
- Servicio en segundo plano (.NET Worker Service) con privilegios elevados; la interfaz no necesita ser administrador.
- Acceso al hardware: LibreHardwareMonitor con el driver PawnIO.
- RGB: OpenRGB como proceso aparte controlado por el servicio.
- Instalador: Inno Setup.
- Firma de código: SignPath Foundation.

## Hoja de ruta

| Fase | Contenido |
| --- | --- |
| 0 | Prototipos: RAM, sensores, ventilador y OpenRGB en el equipo de referencia |
| 1 | Fundación: repositorio, interfaz, servicio y ajustes |
| 2 | Monitorización: sensores, Dashboard y alertas |
| 3 | Fan Control: control manual, curvas y protecciones |
| 4 | RGB Control: colores, efectos y RGB según temperatura |
| 5 | ~~Automatización: perfiles inteligentes y reglas por juego~~ (hecha y descartada el 14/12/2026: no convenció) |
| 6 | Optimización y pruebas |
| 7 | Lanzamiento: instalador firmado y primera versión estable |

## Estructura del repositorio

```text
src/          código fuente (Core, Service, UI)
tests/        pruebas unitarias
prototypes/   prototipos de la Fase 0
docs/         documentación y matriz de compatibilidad
assets/       iconos, imágenes y temas
installers/   scripts de Inno Setup (aún vacío)
```

## Compilar

Requiere el SDK de .NET 10 en Windows.

```powershell
dotnet build Aethervents.sln
dotnet test Aethervents.sln
```

Cada envío a `main` compila, ejecuta las pruebas y publica el instalador y la versión portable en la pre-release «ultima» de GitHub (Releases), que se sustituye en cada compilación y no gasta el almacenamiento de Actions. Una etiqueta `v*` publica una Release normal. Detalles en [`docs/Architecture`](docs/Architecture/README.md).

## Licencia

Aethervents se distribuye bajo la licencia [GPL-3.0](LICENSE). Las dependencias de terceros y sus licencias se listan en [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

## Contribuir

Consulta [`CONTRIBUTING.md`](CONTRIBUTING.md). Para vulnerabilidades, consulta [`SECURITY.md`](SECURITY.md).
