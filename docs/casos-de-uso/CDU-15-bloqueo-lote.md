# CDU-15 · Bloqueo y Retiro de Lote por Alerta Sanitaria

| Campo | Valor |
|-------|-------|
| **ID** | CDU-15 |
| **Actor principal** | Supervisor de Farmacia |
| **Tipo de operación** | Escritura (Inmovilización) |
| **Módulos involucrados** | Almacén General, Quirófano |
| **Grupo funcional** | Farmacovigilancia y alertas |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Bloquea sistémicamente e inmoviliza físicamente lotes con reporte de contaminación o retiro oficial.

## Criterios de aceptación

- [ ] El bloqueo del lote aplica de inmediato en todos los servicios.
- [ ] Un lote bloqueado no se puede dispensar.
- [ ] Registra la inmovilización física y al responsable.

## Flujo principal

1. El supervisor (`FAR_SUPERVISOR`) envía a `POST /api/lotes/bloqueos` la clave, el lote, la acción (`BLOQUEAR`, `RETIRAR` o `LIBERAR`), el motivo, el folio de la alerta sanitaria y su `personalUuid`.
2. Farmacia cambia `inventario.lotes.estado` (`BLOQUEADO`, `RETIRADO` o `ACTIVO`) e invalida la caché de existencias, así que el cambio aplica de inmediato en todos los servicios.
3. Un lote que no está `ACTIVO` no se asigna en PEPS (recetas, vales, despachos y urgencias), no cuenta en `FAR-2`, y sus reservas previas no pueden salir: confirmar la entrega responde `409 LOTE_BLOQUEADO`.
4. La inmovilización (piezas por almacén y ubicación física, piezas reservadas afectadas y responsable) queda en `inventario.bitacora_intermodular` con folio `FAR-BLQ-*`. El aviso a Almacén queda pendiente de acuse.

## Flujos alternos / excepciones

- La misma acción sobre un lote que ya está en ese estado responde `200` con el folio previo (o `null` si nunca hubo uno).
- Un lote `RETIRADO` no se puede bloquear ni liberar: `409 LOTE_RETIRADO`. Solo se libera un lote `BLOQUEADO`: `409 LOTE_NO_BLOQUEADO`.
- Clave o lote inexistente: `404 MEDICAMENTO_NO_ENCONTRADO` / `404 LOTE_NO_ENCONTRADO`. Sin responsable: `400 DATOS_INVALIDOS`.

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).
