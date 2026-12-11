# CDU-12 · Ajuste Posológico por Falla Renal/Hepática

| Campo | Valor |
|-------|-------|
| **ID** | CDU-12 |
| **Actor principal** | Farmacéutico Clínico |
| **Tipo de operación** | Lectura / Alerta |
| **Módulos involucrados** | Expediente Clínico |
| **Grupo funcional** | Seguridad farmacoterapéutica |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: validación clínica) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Sugiere ajuste de dosis si la tasa de filtración glomerular o enzimas hepáticas presentan disfunción.

## Criterios de aceptación

- [ ] Obtiene la TFG / creatinina y las enzimas hepáticas del expediente.
  - Pendiente de Expediente: su resumen clínico todavía no incluye laboratorios. Farmacia los pide y, si no vienen, se capturan en la petición.
- [x] Sugiere un ajuste de dosis cuando hay disfunción.
- [x] Registra si la sugerencia se aceptó o se rechazó.

## Flujo principal

1. El farmacéutico clínico (o un módulo con token `SERVICIO`) pide en `POST /api/validacion-clinica/ajuste-posologico` el ajuste de una receta existente (`folioReceta`).
2. Farmacia obtiene la TFG o creatinina y las enzimas hepáticas (ALT, AST, bilirrubina, Child-Pugh):
   - de la petición, si vienen en `laboratorios`;
   - si no, de Expediente con `IExpedienteClient`, en modo `Simulado` (valores de ejemplo normales) o `Http`. En `Http` se consulta su resumen clínico (`/api/pacientes/{pacienteUuid}/resumen-clinico`, configurable en `Modulos:Expediente:RutaConsulta`), que **hoy trae edad y peso pero no laboratorios**: para evaluar hay que capturarlos en la petición.
3. Clasifica la función renal (normal, disfunción moderada si la TFG < 60, grave si < 30; sin TFG la estima por rangos de creatinina) y la hepática (Child-Pugh B/C, bilirrubina > 2–3 mg/dL o transaminasas > 3 veces el límite normal).
4. Para cada medicamento de la receta aplica el catálogo de ajuste:
   - **Metformina:** máximo 1 g/día con TFG 30-44; suspender con TFG < 30.
   - **Paracetamol:** máximo 2 g/día en disfunción hepática; evitar en la grave.
   - **Morfina:** reducir 50 %.
   - **Insulina:** reducir 25 % con TFG < 30.
   - **Medio de contraste:** evitar sin nefroprotección con TFG < 30.

   La dosis diaria actual se calcula con la dosis y la frecuencia de la receta.
5. Si hay sugerencias, responde `201` con folio `FAR-AJP-*` y estado `PENDIENTE_DECISION`, y registra la evaluación en `validacion_clinica.evaluaciones_clinicas` (`PENDIENTE`).
6. El farmacéutico registra la decisión en `PUT .../{folioAjuste}/decision` (`ACEPTADA`, o `RECHAZADA` con motivo). La evaluación queda `APROBADA` o `RECHAZADA` con el responsable. `GET .../{folioAjuste}` consulta la sugerencia y su decisión.

## Flujos alternos / excepciones

- Función normal o dosis ya dentro del máximo ajustado: `200` con estado `SIN_AJUSTE` y sin folio.
- Sin ningún valor renal ni hepático: `200` con estado `SIN_DATOS`, sin folio; no se afirma que la dosis esté bien. El origen indica de dónde se intentó obtenerlos: `NO_DISPONIBLE` (Expediente caído o sin el paciente), `EXPEDIENTE` (respondió sin laboratorios) o `PETICION` (llegaron vacíos).
- Receta inexistente: `404 RECETA_NO_ENCONTRADA`. Una segunda decisión distinta: `409 AJUSTE_YA_DECIDIDO`. Rechazar sin motivo: `400 DATOS_INVALIDOS`.
- Hospitalin.sql no tiene tabla para reglas de ajuste renal/hepático; el catálogo está en el código hasta que se administre en la base (CDU-30).

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
