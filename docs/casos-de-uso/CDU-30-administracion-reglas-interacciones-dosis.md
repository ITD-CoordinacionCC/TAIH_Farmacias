# CDU-30 · Administración de Reglas de Interacciones Medicamentosas y Dosis Máximas

| Campo | Valor |
|-------|-------|
| **ID** | CDU-30 |
| **Actor principal** | Farmacéutico Clínico |
| **Tipo de operación** | Escritura / Configuración |
| **Módulos involucrados** | — (Interno Farmacia) |
| **Grupo funcional** | Seguridad clínica y farmacovigilancia |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: validación clínica) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Mantiene actualizado el catálogo de pares de interacción farmacológica (con nivel de severidad), rangos de dosis máximas permitidas por grupo etario y etiquetas LASA empleadas por el motor de validación.

**Implementación documentada en esta rama:** El farmacéutico administra pares de interacciones y severidad, máximos de dosis por medicamento y grupo etario, y pares LASA. Las reglas activas se usan al ejecutar la validación clínica.

## Criterios de aceptación

- [x] Permite configurar pares de medicamentos incompatibles con nivel de severidad (leve, moderado, severo).
- [x] Permite definir límites de dosis máximas por principio activo y grupo etario.
- [x] Los cambios en reglas se aplican de inmediato en las validaciones del motor farmacoterapéutico.

## Flujo principal

1. El usuario consulta los catálogos actuales con `GET /api/validacion-clinica/reglas-interacciones`, `GET /api/validacion-clinica/reglas-dosis-maximas` y `GET /api/validacion-clinica/alertas-lasa`.
2. Para crear o modificar una regla, usa `POST` o `PUT` en la ruta correspondiente; la configuración está restringida al rol de farmacéutico.
3. El sistema valida las claves, severidad, grupo etario, dosis, unidad y periodo, guarda la regla y registra el cambio en la bitácora.
4. La siguiente evaluación con `POST /api/validacion-clinica/interacciones` consulta las reglas activas y devuelve los hallazgos correspondientes.

## Flujos alternos / excepciones

- Reglas mal formadas o dosis no positivas se rechazan.
- Una pareja duplicada se actualiza en lugar de crear una segunda regla equivalente.
- Las reglas inactivas se conservan para consulta administrativa pero no participan en la evaluación.

## Definición de terminado

- [x] Administración y lectura de interacciones, dosis máximas y alertas LASA implementadas.
- [x] Prueba unitaria de aplicación inmediata en la validación clínica.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
