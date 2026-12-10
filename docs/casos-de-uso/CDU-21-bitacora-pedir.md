# CDU-21 · Bitácora de Requerimientos Intermodulares (Qué Pedir)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-21 |
| **Actor principal** | Sistema Automatizado / Encargado de Farmacia |
| **Tipo de operación** | Lectura / Escritura (Bitácora) |
| **Módulos involucrados** | Almacén General, Consulta Externa, Piso Hospitalario, Quirófano, Urgencias |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Consolida en una bitácora operativa qué insumos, reposiciones por baja técnica, lotes o datos clínicos debe pedir Farmacia a Almacén General y demás módulos hospitalarios.

## Criterios de aceptación

- [ ] Consolida automáticamente los requerimientos pendientes generados por bajas técnicas, stock mínimo crítico, vales sin surtir y datos clínicos faltantes.
- [ ] Clasifica cada requerimiento por módulo destino (Almacén General, Consulta Externa, Piso, Quirófano o Urgencias), prioridad y estado de atención.
- [ ] Permite auditar y actualizar el estatus de cada requerimiento hasta su cumplimiento.

## Flujo principal

1. El proceso automático `RequerimientosWorker` (cada `Requerimientos:IntervaloMinutos`, 60 por defecto) consolida en `inventario.bitacora_intermodular` lo que Farmacia debe pedir:
   - **Stock mínimo crítico** (hacia `ALM`): medicamentos cuyo disponible (lotes `ACTIVO` y vigentes) es menor o igual a la suma de `cantidad_minima`; pide `max(2·mínimo − disponible, mínimo)` con prioridad `URGENTE` si no hay piezas, o `ALTA` en otro caso.
   - **Vales sin surtir** (hacia `ALM`): piezas pendientes de vales vigentes, por medicamento.
   - **Datos clínicos faltantes** (hacia el módulo que envió la receta: `CE`, `URG`, `HOS`, `QX`): recetas abiertas sin `medicoPersonalUuid` o sin alergias validadas en el expediente.
   - **Bajas técnicas** (hacia `ALM`): se registran en el momento de la baja.
2. Cada requerimiento tiene folio `FAR-REQ-*`, origen, módulo destino, prioridad (`BAJA`, `NORMAL`, `ALTA`, `URGENTE`), estado e historial. No se duplica mientras haya uno abierto con el mismo origen y medicamento (o la misma receta).
3. `GET /api/requerimientos?moduloDestino=&estado=&prioridad=&origen=` y `GET /api/requerimientos/{folio}` muestran la bitácora y el historial de cada requerimiento.
4. `POST /api/requerimientos/{folio}/envio` manda a Almacén los requerimientos de medicamento (`POST /api/solicitudes-insumos`) y guarda su folio.
5. `PUT /api/requerimientos/{folio}/estado` registra el avance (`ENVIADO` → `EN_PROCESO` → `ATENDIDO`, o `CANCELADO`) con el responsable; `ATENDIDO` marca el acuse en la bitácora.

## Flujos alternos / excepciones

- Almacén no responde: el requerimiento sigue `PENDIENTE` con una nota en el historial para reintentarlo. Si Almacén lo rechaza, queda `RECHAZADO`.
- Un requerimiento `ATENDIDO`, `CANCELADO` o `RECHAZADO` no admite cambios (`409 REQUERIMIENTO_CERRADO`); un cambio fuera de orden responde `409 TRANSICION_INVALIDA`.
- Los requerimientos de datos clínicos no se envían a Almacén (`409 REQUERIMIENTO_NO_ENVIABLE`); se les da seguimiento con el cambio de estado.

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-21-bitacora-requerimientos-intermodulares.md`