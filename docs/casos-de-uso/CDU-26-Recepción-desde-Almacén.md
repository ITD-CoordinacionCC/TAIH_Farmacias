# CDU-26 · Recepción Técnica de Lotes desde Almacén

| Campo | Valor |
|-------|-------|
| **ID** | CDU-26 |
| **Actor principal** | Encargado de Farmacia |
| **Tipo de operación** | Escritura (Ingreso) |
| **Módulos involucrados** | Almacén General |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Verifica físicamente contra la remisión de Almacén: número de lote, caducidad, empaque íntegro, registro sanitario y temperatura de arribo antes de sumar al inventario activo.

## Criterios de aceptación

- [ ] Verifica lote, caducidad, empaque, registro sanitario y temperatura contra la remisión.
- [ ] Un rechazo genera un acta de rechazo técnico.
- [ ] Los lotes aceptados entran al inventario activo.

## Flujo principal

1. El encargado (`FAR_AUXILIAR` o `FAR_SUPERVISOR`) captura en `POST /api/recepciones-lotes` el folio de la solicitud, el folio de la salida de Almacén y, por partida: clave, lote, caducidad, cantidad, empaque, registro sanitario y temperatura de arribo.
2. Farmacia consulta el comprobante de la salida en Almacén (`GET /api/solicitudes-insumos/{folio}/comprobantes/{folioSalida}`) y cruza clave, lote y cantidad de cada partida.
3. Cada partida se rechaza si no coincide con la remisión, si está caducada, si el empaque está dañado, si el registro sanitario no está vigente, si el lote está bloqueado o si es de red fría y llegó sin temperatura o fuera de 2 °C a 8 °C.
4. En una sola transacción, los lotes aceptados entran al inventario activo (lote `ACTIVO` con su temperatura de arribo, existencias del almacén central y movimiento `ENTRADA`). Las partidas rechazadas generan el acta de rechazo técnico `FAR-RCH-*`.
5. Farmacia envía el acuse a Almacén (`POST /api/salidas/{folioSalida}/acuse`) con las cantidades aceptadas y rechazadas por `partidaSalidaId`.
6. Responde el folio `FAR-RCP-*`, el estado (`ACEPTADA`, `ACEPTADA_PARCIAL` o `RECHAZADA`), el folio del acta y el estado del acuse. `GET /api/recepciones-lotes/{folioRecepcion}` consulta la recepción.

## Flujos alternos / excepciones

- La misma salida enviada otra vez responde `200` con la recepción previa. Si el acuse había quedado `PENDIENTE`, se reintenta.
- Almacén no reconoce la salida: `404 REMISION_NO_ENCONTRADA`.
- Almacén no responde o está en modo simulado: se recibe solo con la verificación física y el acuse queda `PENDIENTE` hasta el reintento.
- Datos inválidos (`partidaSalidaId` que no es UUID, cantidad menor o igual a 0, fabricación posterior a la caducidad): `400 DATOS_INVALIDOS`.

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-26-recepcion-tecnica-lotes.md`