# CDU-25 · Gestión de Alternativa Terapéutica ante Desabasto en Almacén

| Campo | Valor |
|-------|-------|
| **ID** | CDU-25 |
| **Actor principal** | Farmacéutico / Médico Prescriptor |
| **Tipo de operación** | Lectura / Coordinación |
| **Módulos involucrados** | Almacén General, Consulta Externa, Urgencias, Piso Hospitalario |
| **Grupo funcional** | Seguridad clínica y farmacovigilancia |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: validación clínica) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Cuando Almacén General notifica desabasto temporal del insumo, el sistema sugiere claves equivalentes disponibles del Cuadro Básico al médico tratante para autorizar sustitución.

**Implementación:** Farmacia mantiene un catálogo de equivalencias terapéuticas y propone alternativas con existencia local. La propuesta queda pendiente de autorización clínica; solo la aprobación actualiza la receta.

## Criterios de aceptación

- [x] Al recibir notificación de desabasto temporal desde Almacén General, identifica y sugiere claves terapéuticas equivalentes con existencia disponible en el Cuadro Básico.
- [x] Envía la propuesta de sustitución al médico prescriptor (Consulta Externa, Urgencias o Piso Hospitalario) para su validación y autorización clínica.
- [x] Al autorizarse la sustitución, actualiza la prescripción y habilita el surtimiento con la clave equivalente aprobada.

## Flujo principal

1. Un farmacéutico registra o actualiza la equivalencia en `POST /api/alternativas-terapeuticas/catalogo` o `PUT /api/alternativas-terapeuticas/catalogo/{id}` con su justificación.
2. El sistema consulta `GET /api/alternativas-terapeuticas?claveOrigen={clave}` y muestra solo alternativas activas que tienen lotes activos, vigentes y disponibles.
3. El personal autorizado genera una propuesta con `POST /api/alternativas-terapeuticas/propuestas`, vinculada a una receta y a las claves de origen y alternativa.
4. El médico prescriptor revisa el folio de propuesta y autoriza mediante `POST /api/alternativas-terapeuticas/propuestas/{folioPropuesta}/autorizar`, desde su módulo y en la API externa (puerto 5109), donde la ruta se publicó el 15 de diciembre (PR #101).
5. Antes de modificar la receta, Farmacia vuelve a comprobar la equivalencia, existencia, dosis y vía; registra quién autorizó y deja trazabilidad.

## Flujos alternos / excepciones

- Si la alternativa no pertenece al catálogo o no tiene existencia disponible, no se puede proponer ni aprobar.
- Si la receta ya tiene dispensación o vales emitidos, no se sustituye desde este flujo.
- Si cambian la disponibilidad o la seguridad de la dosis antes de aprobar, la autorización falla y la receta original se conserva.
- La propuesta permanece pendiente hasta que el prescriptor la autoriza; no se envían notificaciones push entre módulos.

## Definición de terminado

- [x] Catálogo, propuesta y autorización implementados con controles de disponibilidad y seguridad.
- [x] Prueba unitaria de autorización clínica.
- [x] Flujo y excepciones documentados.
- [x] Pull request hacia `develop` aprobado y CI en verde.
