# CDU-07 · Suministro Urgente a Carro de Paro / Shock

| Campo | Valor |
|-------|-------|
| **ID** | CDU-07 |
| **Actor principal** | Médico / Enfermero Urgencias |
| **Tipo de operación** | Escritura (Prioridad Alta) |
| **Módulos involucrados** | Urgencias |
| **Grupo funcional** | Distribución hospitalaria |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Liberación inmediata sin bloqueo administrativo para reanimación; posterior conciliación de trazabilidad.

## Criterios de aceptación

- [x] Libera los fármacos sin validaciones administrativas que bloqueen.
- [x] Registra la referencia de urgencia, el identificador del precinto abierto y su fecha/hora; si el dato no está disponible durante la atención, lo exige al conciliar.
- [x] Crea la conciliación en estado `PENDIENTE` y permite cerrarla después con usuario y observaciones.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
