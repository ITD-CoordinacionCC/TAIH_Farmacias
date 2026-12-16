# CDU-08 · Preparación y Despacho Unificado de Dosis Unitaria (SDU) y Kits Quirúrgicos

| Campo | Valor |
|-------|-------|
| **ID** | CDU-08 |
| **Actor principal** | Farmacéutico Clínico / Instrumentista / Anestesiólogo |
| **Tipo de operación** | Escritura (Batch 24h / Transaccional) |
| **Módulos involucrados** | Piso Hospitalario, Quirófano |
| **Grupo funcional** | Distribución hospitalaria |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Unifica la preparación de cajetines individualizados de Dosis Unitaria (SDU) por cama/horario para Piso Hospitalario y el despacho de canastillas con insumos y anestésicos para Quirófano.

## Criterios de aceptación

- [x] Procesa un snapshot versionado de órdenes médicas activas por paciente/cama en una ventana de 24 h; al cambiar o suspender órdenes, permite cancelar el lote anterior y liberar sus reservas antes de enviar el nuevo snapshot.
- [x] Recibe y despacha las partidas de kit asociadas al tipo de intervención programada y conserva esa relación en el registro del despacho.
- [x] Registra la asignación de medicamentos controlados al anestesiólogo y concilia sus cantidades contra una hoja de consumo real identificada.

## Flujo principal

**Dosis unitaria (Piso Hospitalario)**

1. Piso manda `POST /api/despachos-hospitalarios` (`FAR-6`) con `tipoDespacho: UNIDOSIS_SDU`, paciente, cama, una
   ventana de 24 horas (`ventanaInicioUtc`, `ventanaFinUtc`), la versión del snapshot (`versionOrdenes`) y las
   partidas: orden médica (`ordenUuid`), clave, dosis, vía, frecuencia y cantidad. En la web se hace desde **SDU y
   kits quirúrgicos** (`/Hospitalizacion/DespachosHospitalarios`).
2. Las partidas marcadas como suspendidas no se preparan. Se valida la prescripción (dosis, vía y LASA, CDU-11) y los
   avisos van en `observacionesClinicas`.
3. Farmacia crea el despacho `FAR-DSP-…` en preparación y aparta lotes PEPS (primero del subalmacén del módulo). Cada
   detalle guarda la orden, la dosis y la vía. Queda el envío en la bitácora (CDU-22).
4. Responde `201` con `estado` `PREPARANDO`, u `OBSERVADO` si faltó existencia (en ese caso pide resurtido a
   Almacén).
5. Si cambian o se suspenden órdenes, Piso cancela el lote con
   `POST /api/despachos-hospitalarios/{folioDespacho}/cancelar-snapshot` y un motivo: se liberan sus reservas, queda
   `CANCELADO` y se registra en la bitácora. Después manda el snapshot nuevo con otra `versionOrdenes`.

**Kit quirúrgico (Quirófano)**

6. Quirófano manda `tipoDespacho: KIT_QUIRURGICO` con la sala, las partidas y el anestesiólogo, en
   `anestesiologoUuid` o en `personalUuid`. `tipoIntervencion` es opcional y, si llega, queda en el despacho.
7. Se aparta como en el paso 3. Los medicamentos controlados del kit quedan asignados al anestesiólogo.

**Salida y conciliación**

8. Al surtir, Farmacia confirma la salida con `POST /api/despachos-hospitalarios/{folioDespacho}/despachar` y quién
   recibe: las reservas se descuentan, el despacho pasa a `DESPACHADO` y el envío a tránsito.
9. Después de la cirugía, el anestesiólogo concilia el kit con
   `POST /api/despachos-hospitalarios/{folioDespacho}/conciliar-consumo`: la hoja transoperatoria
   (`hojaConsumoReferencia`) y la cantidad consumida de cada narcótico. Farmacia guarda el consumo real, la hoja, la
   fecha y quién concilió, y el kit queda `CONCILIADA`.
10. El estado se consulta con `FAR-7` (`GET /api/despachos-hospitalarios/{folioDespacho}`).

Piso y Quirófano llaman la cancelación (paso 5) y la conciliación del kit (paso 9) en la API externa (puerto 5109),
igual que `FAR-6` y `FAR-7`. Las dos rutas se publicaron ahí el 15 de diciembre (PR #101); antes respondían `404`.
Confirmar la salida (paso 8) es de Farmacia y solo está en la API interna.

## Flujos alternos / excepciones

- Ventana SDU que no cubre exactamente 24 horas, sin `versionOrdenes`, o una partida activa sin `ordenUuid`:
  `400 DATOS_INVALIDOS`. Todas las partidas suspendidas: `400 DESPACHO_SIN_ORDENES_ACTIVAS`.
- `alergiasValidadasExpediente: false`: `400 DATOS_INVALIDOS`.
- Mismo `moduloOrigen` + `folioReferencia` (en SDU, también la misma versión): `200` con el despacho original.
- Kit sin anestesiólogo: `400 DATOS_INVALIDOS`. Kit sin `tipoIntervencion`: se registra igual y
  `observacionesClinicas` lo avisa.
- Cancelar un lote ya despachado: `409 SDU_NO_CANCELABLE`; cancelar un kit: `409 NO_ES_SDU`; cancelar dos veces:
  `200` sin cambios. Despachar un lote cancelado: `409 DESPACHO_CANCELADO`; despachar dos veces: `200`.
- Lote bloqueado o retirado antes de la salida: `409 LOTE_BLOQUEADO`.
- Conciliar un kit que no se ha despachado: `409 KIT_NO_DESPACHADO`. Si concilia alguien que no es el anestesiólogo
  asignado: `403 ANESTESIOLOGO_NO_ASIGNADO`.
- Falta un narcótico del kit en la hoja: `400 NARCOTICO_SIN_CONCILIAR`. Consumo mayor que lo entregado:
  `400 CONSUMO_EXCEDE_KIT`.
- Repetir la conciliación con la misma hoja: `200`; con otra hoja: `409 KIT_YA_CONCILIADO`.
- Folio inexistente: `404 DESPACHO_NO_ENCONTRADO`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
