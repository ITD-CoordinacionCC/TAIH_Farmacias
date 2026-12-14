# CDU-09 · Conciliación y Devolución de Medicación

| Campo | Valor |
|-------|-------|
| **ID** | CDU-09 |
| **Actor principal** | Enfermería de Piso / Quirófano |
| **Tipo de operación** | Escritura (Reingreso) |
| **Módulos involucrados** | Piso Hospitalario, Quirófano |
| **Grupo funcional** | Distribución hospitalaria |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Reintegra al stock fármacos no administrados por alta, cambio de indicación o sobrante de cirugía.

## Criterios de aceptación

- [x] Registra el motivo de la devolución (alta, cambio de indicación o sobrante).
- [x] Solo reintegra al stock si el empaque está íntegro y la caducidad es válida.
- [x] Emite un evento durable de acuse dirigido al módulo origen; queda consultable en la bitácora intermodular hasta que ese módulo confirme recepción.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
