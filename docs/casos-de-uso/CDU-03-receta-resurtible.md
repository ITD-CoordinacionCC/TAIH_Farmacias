# CDU-03 · Procesar y Monitorear Receta Resurtible (Crónicos)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-03 |
| **Actor principal** | Auxiliar de Farmacia / Farmacéutico / Sistema |
| **Tipo de operación** | Lectura / Escritura / Monitoreo |
| **Módulos involucrados** | Consulta Externa, Expediente Clínico |
| **Grupo funcional** | Derechohabiencia y receta |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

El Auxiliar registra y entrega en ventanilla las dotaciones periódicas programadas al paciente crónico mientras el sistema monitorea continuamente el consumo y saldo pendiente hasta que se acabe por completo la medicina prescrita.

## Criterios de aceptación

- [x] Identifica la siguiente dotación con el número de entrega y la fecha programada persistida en la receta.
- [x] Impide surtir antes de la fecha programada, después del vencimiento o una vez agotadas las entregas autorizadas.
- [x] Monitorea continuamente el consumo y actualiza el saldo pendiente de piezas hasta concluir la medicina prescrita.

## Flujo principal

1. El médico prescribe una receta `RESURTIBLE` por `FAR-3` (CDU-02) con `entregasAutorizadas` (de 2 a 6) e
   `intervaloResurtidoDias` (de 1 a 180; 30 si no se manda). Vence a los 90 días de su emisión.
2. Al recibirla, Farmacia aparta la primera entrega por PEPS (CDU-04), la cuenta como entrega 1 y guarda en la receta
   la fecha programada de la siguiente (hoy + el intervalo). El paciente recoge la primera en ventanilla.
3. En **Recetas resurtibles** (`/Dispensacion/Resurtibles`) o con `GET /api/resurtibles/{folioReceta}` se consultan
   las entregas autorizadas, realizadas y restantes, si ya se agotó, la vigencia, la fecha de la siguiente entrega y,
   por partida, la cantidad por entrega, la acumulada y la pendiente (cantidad por entrega × entregas autorizadas −
   lo ya dispensado).
4. A partir de la fecha programada, el auxiliar registra la siguiente con `POST /api/resurtibles/{folioReceta}/entregas`
   (opcional: `auxiliarPersonalUuid` y `folioReferenciaEntrega` para no duplicarla si se reintenta).
5. Farmacia comprueba la vigencia, la fecha programada y que queden entregas. Después descuenta por PEPS la cantidad de
   cada partida, registra la dispensación como entregada y suma lo surtido al acumulado.
6. Actualiza el número de entrega y programa la siguiente (hoy + el intervalo). La receta queda
   `LISTA_PARA_RECOGER`, o `ENTREGADA` con la última entrega.
7. Responde `201` con `entregaNumero`, `entregasAutorizadas`, `entregasRestantes`, `agotada`, `foliosVales`,
   `fechaEntrega` y `fechaSiguienteResurtido`.

## Flujos alternos / excepciones

- Antes de la fecha programada: `409 RESURTIDO_ANTICIPADO` con la fecha de la siguiente entrega.
- Receta vencida: `409 RECETA_VENCIDA` y la receta pasa a `VENCIDA`.
- Entregas agotadas: `409 RESURTIBLE_AGOTADA`.
- Receta ordinaria: `409 NO_ES_RESURTIBLE`. Folio inexistente: `404 RECETA_NO_ENCONTRADA`.
- Mismo `folioReferenciaEntrega` repetido: `200` con la entrega ya registrada, sin descontar de nuevo.
- Sin existencia suficiente: se entrega lo que hay, se genera un vale por el faltante (CDU-05), la receta queda
  `PARCIAL_CON_VALE` y se pide resurtido a Almacén.
- Receta resurtible recibida con más de 90 días de emitida: se rechaza al recibirla (CDU-02).

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
