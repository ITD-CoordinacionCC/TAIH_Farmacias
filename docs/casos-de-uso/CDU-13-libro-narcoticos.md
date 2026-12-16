# CDU-13 · Asiento en Libro Oficial de Narcóticos

| Campo | Valor |
|-------|-------|
| **ID** | CDU-13 |
| **Actor principal** | Farmacéutico Responsable Sanitario |
| **Tipo de operación** | Escritura (Inmutable) |
| **Módulos involucrados** | Seguridad Informática |
| **Grupo funcional** | Medicamentos controlados |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: medicamentos controlados) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Registra cada movimiento de un medicamento controlado con saldo continuo, folio de receta y médico responsable, conforme a la ley sanitaria.

## Criterios de aceptación

- [x] Los asientos son de solo inserción (no se editan ni se borran).
- [x] Cada asiento mantiene el saldo continuo e incluye folio de receta y médico.
- [x] Deja la pista de auditoría para Seguridad Informática.

## Flujo principal

1. El responsable sanitario (`FAR_RESPONSABLE_SANITARIO`) registra en `POST /api/libro-control/asientos` la clave, el lote, el tipo (`ENTRADA`, `SALIDA`, `AJUSTE` con `sentido` `POSITIVO`/`NEGATIVO`, `DEVOLUCION`), la cantidad y su `personalUuid`. Una `SALIDA` exige `folioReceta` y `cedulaMedico`.
2. Farmacia valida que el medicamento sea controlado (`fraccion_controlada`) y calcula el saldo continuo por medicamento, lote y almacén.
3. Inserta el asiento en `controlados.libro_control` con folio `FAR-LIB-*`. No hay rutas para editar ni borrar asientos, y el contexto de escritura rechaza cualquier cambio (`409 LIBRO_CONTROL_INMUTABLE`).
4. Deja la pista de auditoría en `inventario.bitacora_intermodular` hacia Seguridad Informática, pendiente de enviarse por `SEG-1` (`POST /api/bitacora/actividades`, ya publicado por Seguridad; falta el token de servicio de Farmacia).
5. `GET /api/libro-control?claveMedicamento=&numeroLote=` muestra los asientos en orden con su saldo.

## Flujos alternos / excepciones

- Medicamento no controlado: `409 MEDICAMENTO_NO_CONTROLADO`.
- El movimiento dejaría saldo negativo: `409 SALDO_INSUFICIENTE`.
- `SALIDA` sin receta o sin médico, o `AJUSTE` sin sentido: `400 DATOS_INVALIDOS`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
