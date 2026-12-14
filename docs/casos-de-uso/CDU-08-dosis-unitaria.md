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

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
