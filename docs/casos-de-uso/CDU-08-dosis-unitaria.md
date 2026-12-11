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

- [ ] Genera cajetines individualizados por paciente, cama y horario a partir de las órdenes médicas vigentes en lote de 24 h (incorporando cambios y suspensiones).
- [ ] Arma y despacha el kit quirúrgico con insumos y anestésicos según el tipo de intervención programada.
- [ ] Registra los narcóticos asignados al anestesiólogo y concilia el kit contra la hoja de consumo real transoperatorio.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
