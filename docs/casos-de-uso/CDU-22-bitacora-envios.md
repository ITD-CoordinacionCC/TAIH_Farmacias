# CDU-22 · Bitácora de envíos intermodulares

| Campo | Valor |
|---|---|
| **ID** | CDU-22 |
| **Actor principal** | Encargado de Farmacia / Sistema |
| **Módulos involucrados** | Urgencias, Piso, Quirófano, Consulta, Almacén, Imagenología, Banco de Sangre |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y criterios

Registra automáticamente los despachos, kits, solicitudes urgentes y devoluciones físicas vinculadas con otros módulos. Cada envío conserva su destino, tipo, estado y eventos de auditoría. Los criterios de registro, consulta de estado y acuse electrónico están implementados.

## Flujo principal

1. La creación de un despacho hospitalario, especializado o urgente agrega una entrada `PENDIENTE` en `inventario.bitacora_intermodular` dentro de la misma operación que registra el despacho.
2. Al confirmar la salida física, Farmacia registra `EN_TRANSITO` y conserva quién hizo el cambio y cuándo.
3. El módulo receptor registra el acuse con `POST /api/bitacora-envios/{folio}/acuse`, indicando el usuario receptor. Farmacia guarda `ENTREGADO`, la fecha y hora y el usuario que recibió.
4. `GET /api/bitacora-envios` consulta los envíos y `GET /api/bitacora-envios/{folio}` devuelve el historial de estados.
5. Las devoluciones físicas recibidas por Farmacia se registran con su módulo de origen, partida, usuario y acuse en la bitácora.

## Flujos alternos

- El acuse no se puede registrar antes de marcar el envío `EN_TRANSITO` (`409 ENVIO_NO_EN_TRANSITO`).
- Repetir el acuse devuelve el registro existente y no duplica el evento.
- Los módulos consultan por `GET`; el contrato no permite notificaciones push entre módulos.

## Definición de terminado

- [x] Criterios de registro, estado, acuse e historial implementados.
- [x] Pruebas unitarias del flujo de envío y acuse.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
