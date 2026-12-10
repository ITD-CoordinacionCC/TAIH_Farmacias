# CDU-24 · Seguimiento de Solicitud de Resurtido y Activación de Canje

| Campo | Valor |
|-------|-------|
| **ID** | CDU-24 |
| **Actor principal** | Encargado de Farmacia / Sistema |
| **Tipo de operación** | Lectura / Notificación |
| **Módulos involucrados** | Almacén General, Consulta Externa |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Monitorea el estatus de la solicitud en Almacén (Enviada, Autorizada, En Tránsito, Surtida) y activa automáticamente la alerta de disponibilidad para canjear vales pendientes al recibir el lote.

## Criterios de aceptación

- [ ] Monitorea en tiempo real las transiciones de estatus de la solicitud de resurtido en Almacén General (`Enviada`, `Autorizada`, `En Tránsito`, `Surtida`).
- [ ] Al confirmarse la recepción física del lote (`Surtida`), actualiza la bitácora intermodular y activa automáticamente la alerta de disponibilidad para los vales pendientes vinculados.
- [ ] Notifica a ventanilla para habilitar el canje de los vales asociados al lote recibido.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-24-seguimiento-resurtido-activacion-canje.md`