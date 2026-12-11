# CDU-23 · Detección de Desabasto y Solicitud de Resurtido a Almacén General

| Campo | Valor |
|-------|-------|
| **ID** | CDU-23 |
| **Actor principal** | Sistema Automatizado / Encargado de Farmacia |
| **Tipo de operación** | Lectura / Escritura (Solicitud) |
| **Módulos involucrados** | Almacén General, Consulta Externa |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Al detectar existencia en cero, stock mínimo crítico o imposibilidad de surtir recetas, envía automáticamente una solicitud formal de resurtido a Almacén General con cantidad, urgencia y vales vinculados.

**Implementación documentada en esta rama:** El proceso de consolidación detecta inventario disponible en cero o por debajo del mínimo y vales pendientes de surtir. Cada requerimiento incluye clave, cantidad, prioridad y las referencias de vales relacionadas en su detalle auditable. Las solicitudes a Almacén se envían automáticamente.

## Criterios de aceptación

- [x] Detecta automáticamente existencia en cero, stock por debajo del mínimo crítico o recetas sin surtir por desabasto.
- [x] Genera y envía una solicitud formal de resurtido a Almacén General especificando clave institucional, cantidad requerida, nivel de urgencia y folios de vales vinculados.
- [x] Registra la solicitud en la bitácora de requerimientos intermodulares para seguimiento.

## Flujo principal

1. `RequerimientosWorker` ejecuta periódicamente `ConsolidarRequerimientosCommand`.
2. Farmacia calcula el disponible solo con lotes activos y vigentes, compara el saldo con el mínimo y agrupa las cantidades de vales pendientes por clave.
3. Cada requerimiento se guarda en `inventario.bitacora_intermodular` con folio y prioridad. Los folios de vales asociados quedan en el detalle del requerimiento.
4. Para los destinos `ALM`, Farmacia solicita el resurtido automáticamente mediante el cliente intermodular del contrato. El cliente se mantiene simulado cuando el módulo no está conectado.
5. `GET /api/requerimientos` y `GET /api/requerimientos/{folio}` permiten revisar la solicitud y su historial.

## Flujos alternos / excepciones

- Si Almacén no responde o está en modo simulado sin folio, el requerimiento queda `PENDIENTE`; los ciclos posteriores reintentan sin generar folios duplicados.
- Si Almacén rechaza el pedido, el requerimiento pasa a `RECHAZADO` y conserva el motivo en el historial.
- Las solicitudes abiertas por clave y origen evitan repetir automáticamente el mismo pedido.

## Definición de terminado

- [x] Detección periódica y envío automático a Almacén implementados.
- [x] Registro de cantidad, prioridad y vales vinculados en la bitácora.
- [x] Reintento e idempotencia cubiertos por pruebas.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
