# CDU-30 · Administración de Reglas de Interacciones Medicamentosas y Dosis Máximas

| Campo | Valor |
|-------|-------|
| **ID** | CDU-30 |
| **Actor principal** | Farmacéutico Clínico |
| **Tipo de operación** | Escritura / Configuración |
| **Módulos involucrados** | — (Interno Farmacia) |
| **Grupo funcional** | Seguridad clínica y farmacovigilancia |
| **Microservicio** | `Farmacia.ValidacionClinica.Api` |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Mantiene actualizado el catálogo de pares de interacción farmacológica (con nivel de severidad), rangos de dosis máximas permitidas por grupo etario y etiquetas LASA empleadas por el motor de validación.

## Criterios de aceptación

- [ ] Permite configurar pares de medicamentos incompatibles con nivel de severidad (leve, moderado, severo).
- [ ] Permite definir límites de dosis máximas por principio activo y grupo etario.
- [ ] Los cambios en reglas se aplican de inmediato en las validaciones del motor farmacoterapéutico.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-30-administracion-reglas-interacciones-dosis.md`