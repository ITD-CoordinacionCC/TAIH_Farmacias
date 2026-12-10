# CDU-27 · Despacho especializado de medios de contraste y hemoderivados

| Campo | Valor |
|---|---|
| **ID** | CDU-27 |
| **Actor principal** | Farmacéutico clínico / técnico |
| **Módulos involucrados** | Imagenología, Banco de Sangre, Expediente Clínico |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y criterios

Registra despachos especializados con paciente o estudio, medicamento, lote y caducidad. Para medios de contraste verifica la función renal antes de autorizar el despacho y deja el movimiento trazable en la bitácora intermodular.

## Flujo principal

1. El área solicitante registra el despacho con `POST /api/despachos-especializados` y especifica tipo, destino, paciente o estudio y partidas.
2. Farmacia valida la prescripción, existencia y lote; para contraste requiere la evaluación de función renal disponible.
3. El despacho autorizado reserva las partidas y queda consultable con `GET /api/despachos-especializados/{folioDespacho}`.
4. Al confirmar la salida con `POST /api/despachos-especializados/{folioDespacho}/despachar`, Farmacia registra el estado en tránsito y su evento de bitácora.

## Flujos alternos

- Si la función renal está alterada, el despacho de contraste queda bloqueado por nefrotoxicidad.
- Si falta el dato de función renal, el despacho de contraste queda pendiente de validación y no se autoriza la salida.
- Si el lote no tiene saldo disponible o está inactivo/vencido, no se reserva esa partida.
- El receptor consulta el estado del envío; no se envían notificaciones push entre módulos.

## Definición de terminado

- [x] Validación de contraste, trazabilidad de despacho y bitácora intermodular implementadas.
- [x] Pruebas de los criterios clínicos existentes.
- [x] Flujo y excepciones documentados.
- [ ] Pull request hacia `develop` aprobado y CI en verde.
