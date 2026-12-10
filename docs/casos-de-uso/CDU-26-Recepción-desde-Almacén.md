# CDU-26 · Recepción técnica de lotes desde Almacén

| Campo | Valor |
|---|---|
| **ID** | CDU-26 |
| **Actor principal** | Encargado de Farmacia |
| **Módulos involucrados** | Almacén General |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y criterios

Verifica cada partida de la remisión antes de incorporarla al inventario activo: lote, caducidad, empaque, registro sanitario, bloqueo y, para medicamentos de red fría, temperatura de arribo.

## Flujo principal

1. Un auxiliar o supervisor registra la recepción con `POST /api/recepciones-lotes`, indicando la solicitud, salida de Almacén y datos físicos de cada partida.
2. Farmacia consulta el comprobante de salida de Almacén y compara clave, lote y cantidad con lo recibido.
3. Rechaza las partidas que no coinciden, están vencidas o bloqueadas, tienen empaque dañado, registro sanitario inválido o incumplen el rango de 2 °C a 8 °C para red fría.
4. En la operación de recepción, las partidas aceptadas ingresan al inventario central y generan movimientos de entrada; las rechazadas generan un acta de rechazo técnico.
5. Farmacia envía el acuse con las cantidades aceptadas y rechazadas a Almacén. El resultado informa folio de recepción, estado, acta y estado del acuse.
6. Cuando hay al menos una partida aceptada, el evento de recepción física actualiza el requerimiento CDU-24 asociado y habilita la consulta de vales pendientes para canje.
7. `GET /api/recepciones-lotes/{folioRecepcion}` permite consultar la recepción y su resultado.

## Flujos alternos

- Una salida ya recibida devuelve la recepción existente; si el acuse estaba pendiente, intenta enviarlo de nuevo.
- Si Almacén no reconoce la salida, Farmacia rechaza la referencia. Si el módulo no responde o está simulado, el acuse queda pendiente de reintento.
- Las recepciones parciales conservan por partida los resultados aceptados y rechazados; solo lo aceptado afecta existencias.
- Los datos inválidos se rechazan antes de registrar movimientos.

## Definición de terminado

- [x] Validación física, ingreso de lotes, acta de rechazo y acuse implementados.
- [x] Integración de recepción física con el seguimiento CDU-24.
- [x] Pruebas de recepción existentes en la suite.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
