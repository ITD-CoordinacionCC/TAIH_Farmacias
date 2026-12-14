# CDU-01 · Validar Vigencia de Derechos y Cédula (IMSS / Trabajo Social)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-01 |
| **Actor principal** | Auxiliar de Farmacia / Trabajo Social / Sistema |
| **Tipo de operación** | Lectura / Validación (Externa) |
| **Módulos involucrados** | Trabajo Social, Consulta Externa |
| **Grupo funcional** | Derechohabiencia y receta |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

El Auxiliar de Farmacia en ventanilla (o el sistema vía integración) valida que el paciente cuente con cobertura activa mediante el número de cédula proporcionado por Trabajo Social (y NSS/CURP) antes de autorizar el surtido.

## Criterios de aceptación

- [x] Consulta el número de cédula proporcionado por Trabajo Social (y NSS o CURP) contra el servicio de vigencia de derechos.
- [x] Si el paciente no tiene vigencia activa, Trabajo Social no está disponible o la cédula es inválida, se bloquea el surtido y se devuelve el motivo.
- [x] Cada consulta queda registrada con usuario autenticado, fecha, cédula/NSS-CURP y resultado.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
