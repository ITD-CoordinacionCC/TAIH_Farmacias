# CDU-11 · Validación de Dosis, Presentación, Vía de Administración y Alerta LASA

| Campo | Valor |
|-------|-------|
| **ID** | CDU-11 |
| **Actor principal** | Farmacéutico Clínico / Sistema |
| **Tipo de operación** | Lectura / Validación Crítica |
| **Módulos involucrados** | Consulta Externa, Piso Hospitalario, Urgencias |
| **Grupo funcional** | Seguridad clínica y farmacovigilancia |
| **Microservicio** | `Farmacia.ValidacionClinica.Api` |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Verifica que la dosis máxima, forma farmacéutica y vía de administración sean coherentes con la prescripción y emite alertas para medicamentos de alto riesgo o similitud visual/fonética (LASA).

## Criterios de aceptación

- [ ] Valida que la dosis prescrita no exceda la dosis máxima permitida según el grupo etario y las reglas del catálogo clínico.
- [ ] Verifica la coherencia entre la forma farmacéutica (presentación) y la vía de administración indicada en la receta.
- [ ] Emite alertas visuales críticas cuando el medicamento corresponde a fármacos de alto riesgo o con similitud visual/fonética (LASA).

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-11-validacion-dosis-presentacion-via-lasa.md`