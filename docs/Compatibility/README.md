# Matriz de compatibilidad

«Probable» significa que hay indicios y que la Fase 0 debe confirmarlo en el equipo real. Todo lo no probado se marca como tal.

| Componente | Modelo | Sensores | Control | RGB |
| --- | --- | --- | --- | --- |
| CPU | Intel de 12.ª generación | Probable | No aplica | No aplica |
| Placa base | ASUS TUF Gaming B660-Plus WiFi D4 | Probable | Probable; el chip Super I/O debe confirmarse | Probable por USB (Aura); se prueba con OpenRGB |
| GPU | Gigabyte GeForce RTX 3070 Eagle OC 8G Rev 2.0 | Probable | Por verificar; ventiladores semipasivos | Experimental (RGB Fusion 2.0) |
| RAM | 32 GB DDR4 sin iluminación | Uso de memoria | No aplica | No aplica |

## Reglas de alcance de la v1.0

- El RGB de la GPU entra solo si, en la Fase 0, OpenRGB detecta la tarjeta y se puede cambiar su color.
- Quedan fuera el RGB de RAM, de refrigeraciones líquidas y de periféricos, y cualquier marca distinta de ASUS y Gigabyte.
- El software del fabricante (Gigabyte Control Center, RGB Fusion, Aorus Engine, Armoury Crate) puede competir por el mismo hardware.
