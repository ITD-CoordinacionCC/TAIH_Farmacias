# CDU-02 · Validar Autenticidad y Estado de Receta

| Campo | Valor |
|-------|-------|
| **ID** | CDU-02 |
| **Actor principal** | Farmacéutico / Sistema |
| **Tipo de operación** | Lectura / Validación |
| **Módulos involucrados** | Consulta Externa, Urgencias |
| **Grupo funcional** | Derechohabiencia y receta |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Verifica folio único, fecha de prescripción, estatus no surtido y cédula profesional del médico.

## Criterios de aceptación

- [x] Una repetición del mismo origen y folio devuelve el resultado previo sin crear otra receta ni duplicar reservas; una receta ya surtida no se vuelve a entregar.
- [x] Valida que la fecha de prescripción esté dentro de la vigencia de la receta.
- [x] Valida que la cédula profesional corresponda al médico identificado por su UUID en Trabajo Social.
- [x] Todo rechazo devuelve un motivo claro a Consulta Externa / Urgencias.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
