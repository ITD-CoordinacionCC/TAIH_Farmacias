# CDU-27 · Despacho Especializado de Medios de Contraste y Hemoderivados

| Campo | Valor |
|-------|-------|
| **ID** | CDU-27 |
| **Actor principal** | Farmacéutico Clínico / Técnico |
| **Tipo de operación** | Escritura / Validación |
| **Módulos involucrados** | Imagenología, Banco de Sangre, Expediente Clínico |
| **Grupo funcional** | Dispensación hospitalaria y unidosis |
| **Microservicio** | `Farmacia.Dispensacion.Api` |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Gestiona el surtido con trazabilidad de lote para medios de contraste solicitados por Imagenología (validando función renal) y hemoderivados industriales coordinados con Banco de Sangre.

## Criterios de aceptación

- [ ] Valida función renal previa en Expediente Clínico antes de autorizar medios de contraste.
- [ ] Registra trazabilidad exacta de lote y caducidad por estudio o paciente.
- [ ] Genera el registro correspondiente en la bitácora intermodular de envíos.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-27-despacho-medios-contraste-hemoderivados.md`