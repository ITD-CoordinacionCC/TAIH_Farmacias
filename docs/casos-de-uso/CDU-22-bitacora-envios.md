# CDU-22 · Registro en Bitácora de Envíos y Despachos Intermodulares (Qué Enviar)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-22 |
| **Actor principal** | Encargado de Farmacia / Sistema |
| **Tipo de operación** | Escritura / Auditoría |
| **Módulos involucrados** | Urgencias, Piso, Quirófano, Consulta, Almacén, Imagenología, Banco de Sangre |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Registra y da seguimiento en bitácora a todas las entregas programadas, kits, despachos urgentes o devoluciones físicas que Farmacia debe enviar a los otros módulos, con acuse de recibo.

**Implementación:** Registra automáticamente los despachos, kits, solicitudes urgentes y devoluciones físicas vinculadas con otros módulos. Cada envío conserva su destino, tipo, estado y eventos de auditoría. Los criterios de registro, consulta de estado y acuse electrónico están implementados.

## Criterios de aceptación

- [x] Registra automáticamente en bitácora cada entrega programada, kit quirúrgico, despacho urgente o devolución física que debe enviarse desde Farmacia hacia los módulos destino.
- [x] Permite rastrear el estado de cada envío (`Pendiente`, `En Tránsito`, `Entregado`) e incorpora el acuse de recibo electrónico con usuario, fecha y hora de recepción en el área clínica o almacén.
- [x] Conserva un historial auditable de despachos y devoluciones intermodulares para conciliación operativa.

## Flujo principal

1. La creación de un despacho hospitalario, especializado o urgente agrega una entrada `PENDIENTE` en `inventario.bitacora_intermodular` dentro de la misma operación que registra el despacho.
2. Al confirmar la salida física, Farmacia registra `EN_TRANSITO` y conserva quién hizo el cambio y cuándo.
3. El módulo receptor registra el acuse con `POST /api/bitacora-envios/{folio}/acuse`, indicando el usuario receptor. Farmacia guarda `ENTREGADO`, la fecha y hora y el usuario que recibió. El módulo lo manda a la API externa (puerto 5109), donde la ruta se publicó el 15 de diciembre (PR #101).
4. `GET /api/bitacora-envios` consulta los envíos y `GET /api/bitacora-envios/{folio}` devuelve el historial de estados.
5. Las devoluciones físicas recibidas por Farmacia se registran con su módulo de origen, partida, usuario y acuse en la bitácora.

## Flujos alternos / excepciones

- El acuse no se puede registrar antes de marcar el envío `EN_TRANSITO` (`409 ENVIO_NO_EN_TRANSITO`).
- Repetir el acuse devuelve el registro existente y no duplica el evento.
- Los módulos consultan por `GET`; el contrato no permite notificaciones push entre módulos.

## Definición de terminado

- [x] Criterios de registro, estado, acuse e historial implementados.
- [x] Pruebas unitarias del flujo de envío y acuse.
- [x] Flujo y excepciones documentados.
- [x] Pull request hacia `develop` aprobado y CI en verde.
