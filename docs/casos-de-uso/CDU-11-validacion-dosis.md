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

1. Al recibir una receta (`FAR-3`) o una solicitud de dosis unitaria o kit (`FAR-6`), y en `POST /api/validacion-clinica/prescripcion`, Farmacia valida cada partida:
   - **Dosis máxima** según `validacion_clinica.reglas_dosis_maximas` y el grupo etario (`ADULTO`, `PEDIATRICO`, `GERIATRICO`). Compara por toma (`DOSIS`) o por día (`DIA`, usando `frecuenciaHoras`) y convierte g, mg y mcg a la unidad de la regla.
   - **Vía de administración** contra las vías de la presentación en el catálogo. Acepta abreviaturas IV, IM, SC y VO.
   - **Alto riesgo** (`medicamentos.alto_riesgo`): alerta visual crítica de doble verificación.
   - **LASA** según `validacion_clinica.alertas_lasa`: alerta crítica con el medicamento parecido y la medida de prevención.
2. Una dosis excedida o una vía incorrecta dejan la evaluación en `REQUIERE_REVISION`. La validación no bloquea el surtido, igual que la de interacciones.
3. En `FAR-3` y `FAR-6` los avisos de dosis, vía y LASA se agregan a `observacionesClinicas`. En `FAR-3` se guardan además `dosis_validada`, `via_validada` y `alertas_lasa_detectadas` en `validacion_clinica.evaluaciones_clinicas`.
4. `POST /api/validacion-clinica/prescripcion` (`SERVICIO`, `FAR_FARMACEUTICO`, `FAR_SUPERVISOR`) devuelve todas las alertas con su severidad (`CRITICA` o `INFORMATIVA`) para mostrarlas en pantalla. Si recibe `folioReceta`, también guarda la evaluación.

## Flujos alternos / excepciones

- Sin regla de dosis para el medicamento o con una unidad no comparable (por ejemplo UI contra mg): alerta `DOSIS_NO_VERIFICABLE` (informativa) y `dosis_validada = false`.
- `FAR-3` y `FAR-6` no traen la edad del paciente, así que se evalúan como `ADULTO` hasta contar con los datos de Expediente (`EXP-1`).
- Grupo etario inválido: `400 DATOS_INVALIDOS`. Clave o receta inexistente: `404 MEDICAMENTO_NO_ENCONTRADO` / `404 RECETA_NO_ENCONTRADA`.

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-11-validacion-dosis-presentacion-via-lasa.md`