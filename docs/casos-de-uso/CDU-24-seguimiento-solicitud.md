# CDU-24 · Seguimiento de Solicitud de Resurtido y Activación de Canje

| Campo | Valor |
|-------|-------|
| **ID** | CDU-24 |
| **Actor principal** | Encargado de Farmacia / Sistema |
| **Tipo de operación** | Lectura / Notificación |
| **Módulos involucrados** | Almacén General, Consulta Externa |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Monitorea el estatus de la solicitud en Almacén (Enviada, Autorizada, En Tránsito, Surtida) y activa automáticamente la alerta de disponibilidad para canjear vales pendientes al recibir el lote.

**Implementación:** Permite consultar el avance de una solicitud de resurtido con Almacén, diferenciar el estado `SURTIDA` de la recepción física y exponer los vales pendientes para canje cuando los lotes aceptados ya ingresaron al inventario.

## Criterios de aceptación

- [x] Monitorea en tiempo real las transiciones de estatus de la solicitud de resurtido en Almacén General (`Enviada`, `Autorizada`, `En Tránsito`, `Surtida`).
- [x] Al confirmarse la recepción física del lote (`Surtida`), actualiza la bitácora intermodular y activa automáticamente la alerta de disponibilidad para los vales pendientes vinculados.
- [x] Notifica a ventanilla para habilitar el canje de los vales asociados al lote recibido.

## Flujo principal

1. Farmacia consulta `GET /api/requerimientos/{folioRequerimiento}/seguimiento-almacen`. El servicio pregunta a Almacén por el folio externo y devuelve el estado, folios de salida, saldo local y vales pendientes.
2. Cuando Almacén informa `ENVIADA`, `AUTORIZADA` o `EN_TRANSITO`, Farmacia actualiza el seguimiento local. El estado `SURTIDA` indica que Almacén preparó el pedido, pero no que Farmacia haya recibido el medicamento.
3. El encargado registra la recepción física en el flujo CDU-26. Solo los renglones aceptados se suman al inventario activo.
4. Tras la recepción aceptada, Farmacia marca atendido el requerimiento, registra el acuse del responsable y agrega un evento `ValesDisponiblesCanje` consultable por el módulo de ventanilla.
5. El módulo consumidor vuelve a consultar el seguimiento para comprobar recepción física y disponibilidad local antes del canje.

## Flujos alternos / excepciones

- Si no hay folio externo todavía, no se puede consultar el seguimiento del requerimiento.
- Si Almacén no responde, el resultado marca la consulta como simulada o pendiente y conserva el estado previo.
- Si Almacén informa `SURTIDA` pero no hay recepción técnica aceptada, los vales no se consideran disponibles para canje.
- El GET de seguimiento es la fuente de verdad. Además, cada evento `VALES_DISPONIBLES_CANJE` se avisa en vivo:
  la API lo publica en `/hubs/eventos` (SignalR) para los módulos suscritos, y la web lo muestra a ventanilla con
  un enlace a Vales. El aviso no lleva detalle; el consumidor vuelve a consultar el GET. Ver
  [Arquitectura § 11](../arquitectura.md#11-avisos-en-tiempo-real-signalr).

## Definición de terminado

- [x] Consulta de estado de Almacén y diferencia entre surtido y recepción física implementadas.
- [x] Habilitación de consulta de vales tras recepción técnica implementada.
- [x] Pruebas de seguimiento y recepción física.
- [x] Flujo y excepciones documentados.
- [x] Pull request hacia `develop` aprobado y CI en verde.
