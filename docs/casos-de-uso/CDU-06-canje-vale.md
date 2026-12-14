# CDU-06 · Canje y Surtimiento de Vale Pendiente

| Campo | Valor |
|-------|-------|
| **ID** | CDU-06 |
| **Actor principal** | Paciente / Farmacéutico |
| **Tipo de operación** | Escritura (Transaccional) |
| **Módulos involucrados** | Almacén General |
| **Grupo funcional** | Dispensación ambulatoria y vales |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Valida vigencia del vale y realiza la entrega física cuando el lote arriba al hospital.

## Criterios de aceptación

- [x] Valida la vigencia y el estado del vale.
- [x] Surte con asignación PEPS cuando el lote ya está disponible.
- [x] Marca el vale como canjeado y bloquea un segundo canje.

## Flujo principal

1. Almacén surte la clave y Farmacia registra la recepción del lote (CDU-26). Si la recepción corresponde a la
   solicitud de Almacén, Farmacia deja en la bitácora intermodular un aviso `VALES_DISPONIBLES_CANJE` para Consulta
   Externa con los vales pendientes de esa clave, y la web muestra el aviso «Hay vales listos para canje» (CDU-24).
2. El paciente presenta el vale. El auxiliar lo busca por folio o código de barras en **Vales por desabasto**
   (`/Dispensacion/Vales`) o con `GET /api/vales/{folioVale}`.
3. Manda `POST /api/vales/{folioVale}/canjear`, con `cantidadAEntregar` opcional (por defecto, todo lo pendiente).
4. Farmacia valida que el vale esté vigente, en estado `PENDIENTE`, y que la cantidad no exceda lo pendiente.
5. Asigna lotes PEPS y los descuenta de inmediato: registra la salida, una dispensación entregada y el canje en
   `canjes_vales` con la cantidad, la persona y la fecha.
6. Si se cubrió todo lo pendiente, el vale pasa a `CANJEADO`; si no, baja su cantidad pendiente y sigue `PENDIENTE`.
7. La receta pasa a `ENTREGADA` cuando no le quedan vales pendientes ni entregas resurtibles.
8. Responde `200` con `estadoVale`, `folioReceta`, `estadoReceta`, `cantidadEntregada`, `cantidadRestantePendiente`
   y `fechaCanje`.

## Flujos alternos / excepciones

- Vale ya canjeado: `200` con los datos del último canje, sin descontar de nuevo. Así se bloquea un segundo canje.
- Vale vencido: `409 VALE_VENCIDO` y el vale pasa a `VENCIDO`.
- Vale en otro estado: `409 VALE_NO_CANJEABLE`.
- Cantidad mayor que lo pendiente: `400 CANTIDAD_EXCEDE_VALE`. Cantidad cero o negativa: `400 DATOS_INVALIDOS`.
- Sin existencia todavía: `409 STOCK_INSUFICIENTE` y se vuelve a pedir resurtido a Almacén con prioridad alta.
- Existencia parcial: se entrega lo que hay y el vale queda pendiente por el resto.
- Folio o código inexistente: `404 VALE_NO_ENCONTRADO`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
