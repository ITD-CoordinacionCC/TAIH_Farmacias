# CDU-20 · Baja Técnica por Caducidad o Pérdida de Frío

| Campo | Valor |
|-------|-------|
| **ID** | CDU-20 |
| **Actor principal** | Supervisor de Farmacia / Sistema |
| **Tipo de operación** | Escritura (ACID / Eventos) |
| **Módulos involucrados** | Almacén General, Almacenamiento Físico |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Descuenta del inventario disponible los lotes vencidos o dañados por excursiones térmicas en cadena de frío, genera el acta de merma correspondiente y alimenta automáticamente la Bitácora Intermodular para solicitar su reposición.

## Criterios de aceptación

- [ ] Descuenta transaccionalmente (ACID) del inventario disponible los lotes con caducidad vencida o afectados por pérdida de cadena de frío.
- [ ] Genera el folio y acta de baja técnica / merma registrando clave, lote, cantidad, motivo y responsable que autoriza.
- [ ] Publica el evento hacia la Bitácora de Requerimientos Intermodulares (`CDU-21`) para detonar la solicitud de reposición a Almacén General.

## Flujo principal

1. El supervisor (`FAR_SUPERVISOR`) envía a `POST /api/bajas-tecnicas` la clave, el lote, el motivo (`CADUCIDAD`, `PERDIDA_CADENA_FRIO` o `DANO_FISICO`), la cantidad (opcional: todo lo libre) y su `personalUuid`.
2. Farmacia valida que el lote esté vencido (caducidad) o que el medicamento sea de red fría (pérdida de frío).
3. En una sola transacción descuenta las existencias libres, registra un `MovimientoInventario AJUSTE` y deja el lote `RETIRADO` cuando llega a 0.
4. Genera el acta `FAR-BAJ-*` (clave, lote, cantidad, motivo y responsable) y publica en la bitácora intermodular el requerimiento de reposición `FAR-REQ-*` hacia Almacén.
5. `GET /api/bajas-tecnicas/{folioBaja}` consulta el acta.

## Flujos alternos / excepciones

- Con el mismo `folioReferencia` responde `200` con el acta previa, sin descontar otra vez.
- Lote vigente con motivo de caducidad: `409 LOTE_NO_CADUCADO`. Pérdida de frío en un medicamento sin red fría: `409 MEDICAMENTO_SIN_RED_FRIA`.
- Piezas reservadas o cantidad mayor a la libre: `409 EXISTENCIA_RESERVADA` / `409 CANTIDAD_EXCEDE_DISPONIBLE`.

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-20-baja-tecnica-caducidad-frio.md`