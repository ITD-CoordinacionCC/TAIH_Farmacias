# CDU-29 · Auditoría e inventario físico cíclico

| Campo | Valor |
|---|---|
| **ID** | CDU-29 |
| **Actor principal** | Supervisor de Farmacia |
| **Módulos involucrados** | Seguridad Informática, Almacén General |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y criterios

Genera una hoja de conteo ciego por almacén y ubicación. Al capturar los conteos físicos, calcula diferencias, exige justificación cuando hay discrepancia y registra ajustes de kardex con una pista auditable para Seguridad.

## Flujo principal

1. Un supervisor crea una hoja con `POST /api/auditorias-inventario`, indicando el almacén y, opcionalmente, la ubicación física.
2. Consulta `GET /api/auditorias-inventario/{folio}` para recuperar los renglones y sus identificadores. La hoja no revela las cantidades teóricas.
3. Captura las cantidades observadas y la justificación de las diferencias con `POST /api/auditorias-inventario/{folio}/conteos`.
4. Farmacia calcula las diferencias, actualiza el saldo y el movimiento de ajuste en la misma operación, cierra la hoja y registra la entrada de bitácora dirigida a `SEG`.

## Flujos alternos

- Si falta un renglón, se repite un identificador o se omite la justificación de una diferencia, se rechaza el conteo sin cerrar la hoja.
- Si las existencias cambiaron desde la apertura, la auditoría no aplica el ajuste sobre un saldo obsoleto.
- El evento dirigido a Seguridad queda disponible en la bitácora para consulta por sondeo; no depende de notificaciones push.

## Definición de terminado

- [x] Conteo ciego, diferencia y ajuste justificado implementados.
- [x] Prueba unitaria de hoja ciega, ajuste y bitácora.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
