# CDU-04 · Dispensación Automatizada y Entrega en Ventanilla (Solo Recoger)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-04 |
| **Actor principal** | Sistema Automatizado / Auxiliar de Farmacia |
| **Tipo de operación** | Escritura Automatizada (ACID / Eventos) |
| **Módulos involucrados** | Consulta Externa |
| **Grupo funcional** | Dispensación ambulatoria y vales |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Al recibir la receta por evento, el sistema valida automáticamente y cambia estado a `LISTA_PARA_RECOGER` (lote PEPS reservado), `PARCIAL_CON_VALE` o `RECHAZADA`; cuando el paciente acude a ventanilla a recoger, el Auxiliar de Farmacia confirma su identidad y marca `ENTREGADA`.

## Criterios de aceptación

- [x] Al recibir la receta por evento, asigna lotes por fecha de caducidad (PEPS/FIFO) y usa `RowVersion` como token de concurrencia para impedir reservas concurrentes inconsistentes.
- [x] Transiciona automáticamente la receta a `LISTA_PARA_RECOGER`, `PARCIAL_CON_VALE` o `RECHAZADA` con descuento transaccional (ACID) de inventario.
- [x] En ventanilla, exige que el Auxiliar confirme la identidad y el UUID coincida con el paciente de la receta antes de cambiar el estado a `ENTREGADA`.
- [x] Conserva clave de medicamento, lote y cantidad en los detalles históricos de dispensación y el movimiento de salida.

## Flujo principal

1. Al recibir una receta válida (CDU-02), en una sola transacción Farmacia registra la receta y una dispensación en
   proceso.
2. Por cada partida asigna lotes **PEPS**: lotes activos, no caducados y con existencia libre, del que caduca primero
   al último. Aparta la cantidad (sube `cantidad_reservada`, sin descontar todavía) y guarda en
   `detalles_dispensacion` la clave, el lote, el almacén y la cantidad.
3. Cada existencia lleva `row_version` como token de concurrencia: si otra operación la cambió al mismo tiempo, la
   transacción se revierte completa.
4. La receta queda `LISTA_PARA_RECOGER` si se apartó todo, o `PARCIAL_CON_VALE` si faltó existencia (CDU-05). La
   evaluación clínica (interacciones, duplicidades, dosis, vía y LASA; CDU-10 y CDU-11) se registra sin bloquear y sus
   avisos van en `observacionesClinicas`.
5. Cuando el paciente llega a ventanilla, el auxiliar abre la receta en **Recetas y ventanilla** (o la consulta con
   `FAR-4`), confirma su identidad y manda `POST /api/recetas/{folioReceta}/entregar` con `identidadConfirmada: true`
   y el `pacienteUuidConfirmado`.
6. Si el paciente coincide con el de la receta, en una transacción cada reserva se convierte en salida: se descuenta
   la existencia y la reserva y queda un movimiento `SALIDA` con el folio y el usuario.
7. La dispensación pasa a `ENTREGADA` con la fecha y el auxiliar (la persona del token). La receta pasa a `ENTREGADA`
   si no le quedan vales pendientes ni entregas resurtibles.
8. Responde `200` con `estadoReceta`, `estadoDispensacion`, `piezasEntregadas` y `fechaEntrega`.

## Flujos alternos / excepciones

- Sin confirmar la identidad o sin `pacienteUuidConfirmado`: `400 DATOS_INVALIDOS`.
- El paciente confirmado no es el de la receta: `403 IDENTIDAD_PACIENTE_NO_COINCIDE`; no se descuenta nada.
- Receta ya entregada: `200` con los datos de la entrega original, sin volver a descontar.
- Receta sin nada pendiente por entregar (por ejemplo, `RECHAZADA`): `409 ESTADO_INVALIDO_ENTREGA`.
- Un lote apartado se bloqueó o se retiró antes de la entrega (CDU-15): `409 LOTE_BLOQUEADO` y no sale.
- Dos operaciones mueven la misma existencia a la vez: `409 INVENTARIO_CONCURRENCIA`; se vuelve a intentar.
- Folio inexistente: `404 RECETA_NO_ENCONTRADA`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
