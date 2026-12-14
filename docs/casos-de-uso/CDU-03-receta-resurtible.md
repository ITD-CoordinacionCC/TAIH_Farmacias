# CDU-03 · Procesar y Monitorear Receta Resurtible (Crónicos)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-03 |
| **Actor principal** | Auxiliar de Farmacia / Farmacéutico / Sistema |
| **Tipo de operación** | Lectura / Escritura / Monitoreo |
| **Módulos involucrados** | Consulta Externa, Expediente Clínico |
| **Grupo funcional** | Derechohabiencia y receta |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

El Auxiliar registra y entrega en ventanilla las dotaciones periódicas programadas al paciente crónico mientras el sistema monitorea continuamente el consumo y saldo pendiente hasta que se acabe por completo la medicina prescrita.

## Criterios de aceptación

- [x] Identifica la siguiente dotación con el número de entrega y la fecha programada persistida en la receta.
- [x] Impide surtir antes de la fecha programada, después del vencimiento o una vez agotadas las entregas autorizadas.
- [x] Monitorea continuamente el consumo y actualiza el saldo pendiente de piezas hasta concluir la medicina prescrita.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
