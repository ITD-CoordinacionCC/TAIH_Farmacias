# CDU-10 · Detección de Interacciones y Duplicidades

| Campo | Valor |
|-------|-------|
| **ID** | CDU-10 |
| **Actor principal** | Motor Farmacoterapéutico / Farmacéutico |
| **Tipo de operación** | Lectura Analítica |
| **Módulos involucrados** | Expediente Clínico, Consulta Externa, Piso Hospitalario, Urgencias |
| **Grupo funcional** | Seguridad farmacoterapéutica |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: validación clínica) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Cruza los medicamentos prescritos simultáneamente y emite alertas de riesgo leve, moderado o severo, además de detectar duplicidad terapéutica.

## Criterios de aceptación

- [x] Cruza todos los medicamentos activos del paciente.
- [x] Clasifica cada alerta como leve, moderada o severa.
- [x] Detecta duplicidad terapéutica.

## Flujo principal

1. Al recibir una receta (`FAR-3`), o en `POST /api/validacion-clinica/interacciones` con `pacienteUuid`, `folioReceta` (opcional) y las partidas (`claveMedicamento`), Farmacia evalúa cada combinación de medicamentos.
2. **Interacciones:** cada par de claves se compara contra `validacion_clinica.reglas_interacciones`. Si existe una regla, se emite una alerta con su nivel de severidad y la descripción de la regla.
3. **Duplicidades:** se marca `MISMA_RECETA` cuando una clave se repite en las partidas, y `TRATAMIENTO_ACTIVO_24H` cuando el paciente ya tiene una receta activa con esa clave en las últimas 24 horas.
4. La evaluación **no bloquea** el surtido: los avisos se agregan a `observacionesClinicas` y el resultado se guarda en `validacion_clinica.evaluaciones_clinicas`.
5. `GET /api/validacion-clinica/evaluaciones/{folioReceta}` muestra las evaluaciones de una receta y `GET /api/validacion-clinica/reglas-interacciones` lista las reglas vigentes.

## Flujos alternos / excepciones

- Clave inexistente: `404 MEDICAMENTO_NO_ENCONTRADO`.
- Receta inexistente al consultar evaluaciones: `404 RECETA_NO_ENCONTRADA`.
- Datos incompletos (sin paciente o sin partidas): `400 DATOS_INVALIDOS`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
