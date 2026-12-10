# CDU-23 · Detección de desabasto y solicitud de resurtido

| Campo | Valor |
|---|---|
| **ID** | CDU-23 |
| **Actor principal** | Sistema Automatizado / Encargado de Farmacia |
| **Módulos involucrados** | Almacén General, Consulta Externa |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y criterios

El proceso de consolidación detecta inventario disponible en cero o por debajo del mínimo y vales pendientes de surtir. Cada requerimiento incluye clave, cantidad, prioridad y las referencias de vales relacionadas en su detalle auditable. Las solicitudes a Almacén se envían automáticamente.

## Flujo principal

1. `RequerimientosWorker` ejecuta periódicamente `ConsolidarRequerimientosCommand`.
2. Farmacia calcula el disponible solo con lotes activos y vigentes, compara el saldo con el mínimo y agrupa las cantidades de vales pendientes por clave.
3. Cada requerimiento se guarda en `inventario.bitacora_intermodular` con folio y prioridad. Los folios de vales asociados quedan en el detalle del requerimiento.
4. Para los destinos `ALM`, Farmacia solicita el resurtido automáticamente mediante el cliente intermodular del contrato. El cliente se mantiene simulado cuando el módulo no está conectado.
5. `GET /api/requerimientos` y `GET /api/requerimientos/{folio}` permiten revisar la solicitud y su historial.

## Flujos alternos

- Si Almacén no responde o está en modo simulado sin folio, el requerimiento queda `PENDIENTE`; los ciclos posteriores reintentan sin generar folios duplicados.
- Si Almacén rechaza el pedido, el requerimiento pasa a `RECHAZADO` y conserva el motivo en el historial.
- Las solicitudes abiertas por clave y origen evitan repetir automáticamente el mismo pedido.

## Definición de terminado

- [x] Detección periódica y envío automático a Almacén implementados.
- [x] Registro de cantidad, prioridad y vales vinculados en la bitácora.
- [x] Reintento e idempotencia cubiertos por pruebas.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
