# CDU-31 · Reposición de carros rojos, botiquines y traspasos internos

| Campo | Valor |
|---|---|
| **ID** | CDU-31 |
| **Actor principal** | Auxiliar / farmacéutico |
| **Módulos involucrados** | Urgencias, Piso Hospitalario, Quirófano |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y criterios

Registra transferencias de lotes entre Farmacia Central y subalmacenes, consumo de carros o botiquines, reposición automática desde Central y alertas de caducidad en subalmacenes.

## Flujo principal

1. El usuario registra el traspaso con `POST /api/traspasos-internos`, indicando lote, origen, destino, cantidad y referencia única.
2. Farmacia valida que el lote esté activo y vigente, verifica el saldo disponible y actualiza origen, destino y kardex en una transacción.
3. Después de un consumo, el usuario informa las partidas con `POST /api/traspasos-internos/consumos-carro`.
4. El sistema descuenta el consumo de lotes locales por FEFO, registra el despacho del carro o botiquín y repone la cantidad consumida desde lotes vigentes de Farmacia Central.
5. `GET /api/traspasos-internos/alertas-caducidad?dias={n}` muestra lotes vencidos o próximos a caducar dentro de subalmacenes activos.

## Flujos alternos

- Repetir una transferencia con la misma referencia y los mismos datos devuelve su folio previo sin mover existencias otra vez; reutilizarla con otros datos se rechaza.
- La misma regla de idempotencia aplica a la referencia del consumo.
- Si no hay saldo local suficiente, lote vigente o existencia central para reponer, la operación no se confirma parcialmente.
- La reposición selecciona por fecha de caducidad (FEFO), por lo que puede recibirse en un lote distinto del consumido.

## Definición de terminado

- [x] Traspaso atómico e idempotente implementado.
- [x] Consumo, reposición automática y alertas de caducidad implementados.
- [x] Prueba unitaria de traspaso, repetición y reposición.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
