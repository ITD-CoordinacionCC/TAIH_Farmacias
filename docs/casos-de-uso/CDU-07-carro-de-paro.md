# CDU-07 · Suministro Urgente a Carro de Paro / Shock

| Campo | Valor |
|-------|-------|
| **ID** | CDU-07 |
| **Actor principal** | Médico / Enfermero Urgencias |
| **Tipo de operación** | Escritura (Prioridad Alta) |
| **Módulos involucrados** | Urgencias |
| **Grupo funcional** | Distribución hospitalaria |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Liberación inmediata sin bloqueo administrativo para reanimación; posterior conciliación de trazabilidad.

## Criterios de aceptación

- [x] Libera los fármacos sin validaciones administrativas que bloqueen.
- [x] Registra la referencia de urgencia, el identificador del precinto abierto y su fecha/hora; si el dato no está disponible durante la atención, lo exige al conciliar.
- [x] Crea la conciliación en estado `PENDIENTE` y permite cerrarla después con usuario y observaciones.

## Flujo principal

1. Urgencias, Hospitalización o Quirófano (token `SERVICIO`), o el auxiliar desde **Urgencias (Carro rojo)**
   (`/Hospitalizacion/UrgenciasStat`), manda `POST /api/solicitudes-urgentes` (`FAR-5`) con `moduloOrigen`,
   `folioReferencia`, las partidas (clave y cantidad) y, opcionales, paciente, personal, destino, prioridad, motivo,
   `precintoId` y `fechaAperturaPrecinto`.
2. **Sin bloqueos administrativos:** no se validan derechos, receta ni reglas clínicas; solo que las claves existan.
3. Farmacia descuenta de inmediato por PEPS, empezando por el subalmacén del módulo (Urgencias para `URG`, Quirófano
   para `QX`, Farmacia Central para los demás), con folio `FAR-URG-…`.
4. Por cada partida registra la solicitud urgente con la referencia de urgencia (`módulo:folioReferencia`), el
   destino, la prioridad, el precinto si llegó (con su fecha de apertura, o la hora actual si no se mandó) y la
   conciliación en `PENDIENTE`.
5. Deja el envío `DESPACHO_URGENTE` en la bitácora de envíos (CDU-22), en tránsito si se surtió algo.
6. Responde `201` con `folioDespacho` y `estado`: `DESPACHADO`, `PARCIAL` o `PENDIENTE` (sin existencia). El
   despacho se consulta con `FAR-7`, que muestra el precinto.
7. Pasada la atención, se cierra la conciliación con `POST /api/urgencias/{folioDespacho}/conciliar` (en la web,
   **Cerrar conciliación de trazabilidad**): precinto y fecha de apertura si no se registraron al inicio, y
   observaciones. Queda `CONCILIADA` con la fecha y el usuario (la persona del token). Es una ruta de la API
   interna: la conciliación la cierra el personal de Farmacia desde la web, así que la API externa no la publica.

## Flujos alternos / excepciones

- Mismo `moduloOrigen` + `folioReferencia`: `200` con el folio y el estado originales, sin descontar de nuevo.
- Existencia insuficiente: se entrega lo que hay (`PARCIAL`) o nada (`PENDIENTE`) y se manda una requisición STAT a
  Almacén por el faltante.
- Conciliar sin precinto registrado y sin mandarlo: `400 PRECINTO_PENDIENTE`. Fecha de apertura en el futuro:
  `400 DATOS_INVALIDOS`.
- Urgencia ya conciliada: `200` con la fecha de la conciliación original.
- Folio inexistente al conciliar: `404 URGENCIA_NO_ENCONTRADA`. Clave inexistente: `404 MEDICAMENTO_NO_ENCONTRADO`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
