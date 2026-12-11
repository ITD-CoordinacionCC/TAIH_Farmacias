# CDU-14 · Registro de Sospecha de Reacción Adversa (SRAM)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-14 |
| **Actor principal** | Médico / Farmacéutico |
| **Tipo de operación** | Escritura (Evento) |
| **Módulos involucrados** | Consulta Externa, Urgencias, Piso Hospitalario, Quirófano, Imagenología, Expediente Clínico |
| **Grupo funcional** | Farmacovigilancia y alertas |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: validación clínica) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Captura incidentes adversos (fármaco, lote, manifestaciones clínicas, gravedad y desenlace) y permite que el farmacéutico los confirme o descarte.

## Criterios de aceptación

- [x] Captura fármaco, lote, manifestaciones clínicas, gravedad y desenlace.
- [x] Vincula la notificación al expediente del paciente.
- [x] Publica el evento para farmacovigilancia.

## Flujo principal

1. Un módulo clínico (`CE`, `URG`, `HOS`, `QX`, `IMG`) envía la SRAM a `FAR-11` (`POST /api/reacciones-adversas`) con token `SERVICIO`.
2. Farmacia valida la clave institucional, la gravedad (`LEVE`, `MODERADA`, `GRAVE`, `MORTAL`) y la fecha del incidente. Si ya existe una SRAM con el mismo `moduloOrigen` + `folioReferencia`, responde `200` con el folio previo.
3. Guarda la sospecha en `validacion_clinica.reacciones_adversas` (`MORTAL` se guarda como `SERIA`; el estado inicial es `SOSPECHA`) y vincula el lote si existe en el inventario; si no, conserva el número de lote reportado.
4. Publica el evento `SRAM_REGISTRADA` en `inventario.bitacora_intermodular` y deja pendiente el vínculo hacia Expediente (`EXP-2`).
5. El farmacéutico (`FAR_FARMACEUTICO`) confirma o descarta la SRAM con su causalidad (escala OMS-UMC) en `PUT /api/reacciones-adversas/{folioSram}/evaluacion`.
6. `FAR-12` (`GET /api/reacciones-adversas/{folioSram}`) devuelve el estado (`EN_EVALUACION`, `CONFIRMADA`, `DESCARTADA`) y la causalidad.

## Flujos alternos / excepciones

- Clave inexistente: `404 MEDICAMENTO_NO_ENCONTRADO`.
- Datos inválidos: `400 DATOS_INVALIDOS`.
- Folio inexistente: `404 SRAM_NO_ENCONTRADA`.
- Segunda evaluación distinta de la primera: `409 SRAM_YA_EVALUADA`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
