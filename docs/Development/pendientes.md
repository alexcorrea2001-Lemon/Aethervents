# Pendientes y mejoras anotadas

Ideas y correcciones que el usuario ha pedido anotar para hacerlas más adelante. Se marcan al completarlas.

## Dashboard (comentarios tras probar la Fase 2, 2026-12-09)

- [ ] **Dashboard personalizable.** Poder elegir qué tarjetas se ven, su orden y, a futuro, qué sensores muestra cada una. Guardar la disposición en `ui.json`.
- [ ] **Nombres y agrupación de ventiladores.** Hoy salen como `Fan #1`…`Fan #7` y no se sabe cuál es cuál. Hacer:
  - Permitir renombrar cada ventilador (por ejemplo «Frontal», «Trasero», «Bomba AIO») y guardarlo.
  - Agruparlos: ventiladores de caja, bomba de la AIO y ventiladores de la gráfica (ya se distinguen con «GPU ·»).
  - Tabla de nombres predeterminados para la placa de referencia (ASUS TUF GAMING B660-PLUS WIFI D4) una vez identificados los cabezales físicos.
  - Pista para identificarlos: en la prueba de la Fase 0 la bomba de la AIO MSI MAG CoreLiquid P240 giraba a unos 4200 RPM. En la captura del Dashboard, `Fan #6` marca unas 4066 RPM, así que podría ser la bomba. **Sin confirmar**: hay que verificarlo antes de etiquetarla. La bomba nunca se controla, solo se monitoriza.
- [ ] **Rediseñar las gráficas.** El usuario las ve «feas». Ideas a valorar: relleno suave bajo la línea, línea más suave, rango del eje más estable (el eje salta entre 30°–45° y 20°–40° según los datos), valor al pasar el ratón y marca de la hora. Mismo cuidado con la memoria (sin librerías externas).

## Ya previsto en la hoja de ruta (Fase 2, segunda entrega)

- [ ] Historial de 7 días en disco.
- [ ] Alertas con notificación.
- [ ] Exportación a CSV.
- [ ] Renombrar y ocultar sensores (enlaza con los nombres de ventiladores de arriba).

## Comprobaciones menores

- [ ] Memoria total: el Dashboard indica 33,8 GB en un equipo de 4×8 GB (32 GB). Revisar si la suma «usada + disponible» incluye memoria reservada y corregirlo.
- [ ] Comparar 3 o 4 lecturas con HWiNFO o Fan Control (temperatura de CPU y GPU, algún ventilador).
