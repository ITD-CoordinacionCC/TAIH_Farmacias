# CDU-09 · Conciliación y Devolución de Medicación

| Campo | Valor |
|-------|-------|
| **ID** | CDU-09 |
| **Actor principal** | Enfermería de Piso / Quirófano |
| **Tipo de operación** | Escritura (Reingreso) |
| **Módulos involucrados** | Piso Hospitalario, Quirófano |
| **Grupo funcional** | Distribución hospitalaria |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Reintegra al stock fármacos no administrados por alta, cambio de indicación o sobrante de cirugía.

## Criterios de aceptación

- [x] Registra el motivo de la devolución (alta, cambio de indicación o sobrante).
- [x] Solo reintegra al stock si el empaque está íntegro y la caducidad es válida.
- [x] Emite un evento durable de acuse dirigido al módulo origen; queda consultable en la bitácora intermodular hasta que ese módulo confirme recepción.

## Flujo principal

1. Piso, Quirófano o Urgencias (token `SERVICIO`), o un usuario de Farmacia desde **Devoluciones**
   (`/Hospitalizacion/Devoluciones`), manda `POST /api/devoluciones` (`FAR-10`) con `moduloOrigen`, `folioReferencia`,
   el despacho de origen (`folioDespachoOrigen`), paciente, personal, el motivo (alta, cambio de indicación o sobrante
   de cirugía) y las partidas: clave, número de lote, cantidad, si el empaque está íntegro (`empaqueIntegro`, `true`
   por defecto) y la condición.
2. Por cada partida busca el lote por su número (si no lo encuentra, el último lote de la clave).
3. **Solo reingresa** lo que tiene el empaque íntegro, el lote sin caducar y una condición distinta de `DANADO`,
   `CADUCADO` o `NO_APTO`: suma la cantidad a la existencia del lote (o a Farmacia Central si no tenía) y registra un
   movimiento `DEVOLUCION`. Lo demás se registra como merma con su condición.
4. Guarda la devolución conciliada con el motivo, quién la registró y el detalle de cada partida (condición y si
   reingresó).
5. Deja dos registros en la bitácora intermodular: la recepción física (`DEVOLUCION_FISICA_RECIBIDA`) y el acuse
   `ACUSE_DEVOLUCION` dirigido al módulo de origen. El acuse queda pendiente, y se puede consultar en la **Bitácora de
   envíos** y en `GET /api/bitacora-envios`, hasta que ese módulo confirme con
   `POST /api/bitacora-envios/{folio}/acuse` (CDU-22).
6. Responde `201` con `folioDevolucion` (`FAR-DEV-…`) y `estado`: `CONCILIADA_REINGRESO` si todo reingresó o
   `CONCILIADA_MERMA` si algo fue merma.

## Flujos alternos / excepciones

- Mismo `moduloOrigen` + `folioReferencia`: `200` con el folio y el estado originales, sin reingresar de nuevo.
- Empaque abierto o dañado, lote caducado o condición `DANADO`, `CADUCADO` o `NO_APTO`: merma, sin reingreso.
- Sin motivo: se registra «Devolución médica desde» y el módulo.
- Clave sin lotes previos: se crea un lote de devolución (`LOT-DEV-…`) con caducidad a 12 meses.
- Clave inexistente o inactiva: `404 MEDICAMENTO_NO_ENCONTRADO`. Sin partidas o cantidad cero:
  `400 DATOS_INVALIDOS`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
