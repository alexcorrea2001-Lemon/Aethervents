# Matriz de compatibilidad

«Probable» significa que hay indicios y que la Fase 0 debe confirmarlo en el equipo real. Todo lo no probado se marca como tal.

| Componente | Modelo | Sensores | Control | RGB |
| --- | --- | --- | --- | --- |
| CPU | Intel Core i5-12600KF | Sí | No aplica | No aplica |
| Placa base | ASUS TUF Gaming B660-Plus WiFi D4 | Sí (Nuvoton NCT6798D); dos sondas inválidas | Sí: 7 canales; control probado en el canal 4 | Sí, con OpenRGB |
| GPU | Gigabyte GeForce RTX 3070 Eagle OC 8G Rev 2.0 | Sí | 2 ventiladores marcados como controlables; por probar | Sí, con OpenRGB (RGB Fusion 2.0) |
| Refrigeración | MSI MAG CoreLiquid P240 | RPM de la bomba (canal 5) | Bomba a velocidad fija: solo monitorización; ventiladores del radiador por la placa | Sin iluminación |
| RAM | 32 GB DDR4 sin iluminación | Uso de memoria | No aplica | No aplica |

## Reglas de alcance de la v1.0

- El RGB de la GPU entra en la v1.0: OpenRGB la detecta y cambia su color (Fase 0).
- Quedan fuera el RGB de RAM, de refrigeraciones líquidas y de periféricos, y cualquier marca distinta de ASUS y Gigabyte.
- El software del fabricante (Gigabyte Control Center, RGB Fusion, Aorus Engine, Armoury Crate) puede competir por el mismo hardware.
