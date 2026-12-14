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

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
