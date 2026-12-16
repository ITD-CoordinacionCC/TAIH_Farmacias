# Farmacia.Dispensacion.Api

API REST del Servicio de Farmacias (.NET 10, puerto 5109). La misma imagen corre como dos APIs: la **interna**, para
la web de Farmacia, y la **externa**, para los otros módulos ([abajo](#dos-apis-interna-y-externa)). Cómo levantarla
y llamarla desde otro módulo está en el [README principal](../../README.md); ejemplos completos de petición y
respuesta, en la [guía de integración](../../docs/integracion.md).

| Proyecto | Qué tiene |
|----------|-----------|
| `Farmacia.Dispensacion.Api` | Controladores, autenticación, manejo de errores, procesos en segundo plano, el hub de eventos (`Hubs/`), la lista de rutas de la API externa (`Middleware/SuperficieApiMiddleware.cs`) y la revisión de servicios (`Salud/`) |
| `Farmacia.Dispensacion.Application` | Commands y queries (MediatR) y sus validadores, en `Features/` |
| `Farmacia.Dispensacion.Domain` | Entidades, enumeraciones y excepciones |
| `Farmacia.Dispensacion.Infrastructure` | Persistencia (escritura y réplica de lectura) y clientes de otros módulos (`ExternalClients/`) |

En modo Development, Swagger (`/swagger`) muestra todos los endpoints con un ejemplo que funciona contra los datos de
demostración y, en cada uno, los roles que lo pueden usar.

## Dos APIs: interna y externa

`Api:Superficie` decide qué es cada contenedor:

| | API interna (`Interna`, por defecto) | API externa (`Intermodular`) |
|---|---|---|
| Quién la usa | Solo `Farmacia.Web` | Los otros módulos del hospital |
| Puerto en Docker | Ninguno en el host (red `red-interna`) | 5109 (red `red-intermodular`) |
| Rutas | Todas | Solo las del contrato; las demás responden `404` |
| Hub de eventos y revisión de servicios | Sí | No |
| Workers y siembra de demostración | Sí | No (apagados en `docker-compose.yml`) |
| Swagger (Development) | Todos los endpoints | Solo los públicos |

La API externa deja pasar:

- `POST /api/auth/token` y `GET /salud`;
- `FAR-1` a `FAR-12` y `POST /api/derechos/validar`;
- `POST /api/despachos-hospitalarios/{folio}/cancelar-snapshot` y `.../conciliar-consumo` (caso de uso 08);
- `POST /api/bitacora-envios/{folio}/acuse` (caso de uso 22);
- `POST /api/alternativas-terapeuticas/propuestas/{folio}/autorizar` (caso de uso 25);
- `GET /api/medicamentos/cambios` (caso de uso 28).

La tabla con quién llama cada una está en la
[guía de integración](../../docs/integracion.md#rutas-que-publica-la-api-externa). Para publicar una ruta nueva hay
que agregarla a `RutasPublicas` en `SuperficieApiMiddleware` y a `SuperficieApiTests`.

## Llamar a la API

- **Token:** `POST /api/auth/token` (sin autenticación), con `client_id` y `client_secret` como formulario o JSON.
  Opcionales: `rol` (por defecto `SERVICIO`) y `personal_uuid`, la persona que opera. El token llega en
  `data.attributes.accessToken` y se manda en `Authorization: Bearer <token>`. Con `Modulos:Seguridad:Modo=Http`
  también se aceptan los tokens de Seguridad Informática.
- **Cuerpo:** `{ "data": { "type": "...", "attributes": { ... } } }`. Algunos endpoints aceptan también el cuerpo
  plano, pero el envoltorio funciona en todos. Las claves de medicamento se aceptan con o sin puntos y se responden
  sin ellos.
- **Errores:** lista `errors` con `code`, `title`, `detail` y `status`. Sin token: `401 NO_AUTENTICADO`; con un rol
  que no tiene permiso: `403 ROL_SIN_PERMISO`; datos inválidos: `400 DATOS_INVALIDOS`, un error por campo.
- **Idempotencia:** recetas, solicitudes urgentes, despachos y devoluciones se identifican por `moduloOrigen` +
  `folioReferencia`. Repetir la petición responde `200` con el registro original en lugar de crear otro.
- **Quién queda registrado:** la persona del claim `personalUuid` del token; si no lo trae, el sujeto (`sub`).

## Endpoints

Roles: **Serv** = `SERVICIO` (otros módulos), **Aux** = `FAR_AUXILIAR`, **Farm** = `FAR_FARMACEUTICO`,
**Resp** = `FAR_RESPONSABLE_SANITARIO`, **Sup** = `FAR_SUPERVISOR`. «Todos» son los cinco. Los roles
`FAR_AUXILIAR_FARMACIA` y `FAR_SUPERVISOR_FARMACIA` de Seguridad valen igual que `FAR_AUXILIAR` y `FAR_SUPERVISOR`.

### Dispensación (CDU-01 a CDU-06)

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `POST /api/derechos/validar` | Vigencia de derechos en Trabajo Social | Serv, Aux, Farm, Sup |
| `POST /api/recetas` (`FAR-3`) | Recibir una receta, validarla y apartar lotes | Serv, Aux, Farm, Sup |
| `GET /api/recetas/{folioReceta}` (`FAR-4`) | Estado de la receta, sus vales y entregas | Serv, Aux, Farm, Sup |
| `POST /api/recetas/{folioReceta}/entregar` (también `/api/dispensaciones/{folioReceta}/entregar`) | Entrega en ventanilla con identidad confirmada | Serv, Aux, Farm, Sup |
| `GET /api/resurtibles/{folioReceta}` | Entregas realizadas, restantes y saldo de una resurtible | Serv, Aux, Farm, Sup |
| `POST /api/resurtibles/{folioReceta}/entregas` | Siguiente entrega de una resurtible | Serv, Aux, Farm, Sup |
| `GET /api/vales/{folioVale}` | Consultar un vale por folio o código de barras | Serv, Aux, Farm, Sup |
| `POST /api/vales/{folioVale}/canjear` | Canjear un vale contra existencias | Serv, Aux, Farm, Sup |

### Distribución hospitalaria (CDU-07 a CDU-09 y CDU-27)

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `POST /api/solicitudes-urgentes` (`FAR-5`) | Suministro urgente a carro de paro, sin bloqueos | Serv, Aux, Farm, Sup |
| `POST /api/urgencias/{folioDespacho}/conciliar` | Cerrar la conciliación de una urgencia (precinto) | Serv, Aux, Farm, Sup |
| `POST /api/despachos-hospitalarios` (`FAR-6`) | Dosis unitaria (SDU) o kit quirúrgico | Serv, Aux, Farm, Sup |
| `GET /api/despachos-hospitalarios/{folioDespacho}` (`FAR-7`) | Estado del despacho (también de urgencias) | Serv, Aux, Farm, Sup |
| `POST /api/despachos-hospitalarios/{folioDespacho}/despachar` | Confirmar la salida física | Serv, Aux, Farm, Sup |
| `POST /api/despachos-hospitalarios/{folioDespacho}/conciliar-consumo` | Hoja de consumo real del kit (solo el anestesiólogo asignado) | Serv, Aux, Farm, Sup |
| `POST /api/despachos-hospitalarios/{folioDespacho}/cancelar-snapshot` | Cancelar un lote SDU y liberar sus reservas | Serv, Aux, Farm, Sup |
| `POST /api/despachos-especializados` (`FAR-8`) | Medios de contraste y hemoderivados | Serv, Aux, Farm, Sup |
| `GET /api/despachos-especializados/{folioDespacho}` (`FAR-9`) | Estado del despacho especializado | Serv, Aux, Farm, Sup |
| `POST /api/despachos-especializados/{folioDespacho}/despachar` | Confirmar la salida física | Serv, Aux, Farm, Sup |
| `POST /api/devoluciones` (`FAR-10`) | Devolución de medicación no administrada | Todos |

### Validación clínica y farmacovigilancia (CDU-10 a CDU-12, CDU-14, CDU-25 y CDU-30)

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `POST /api/validacion-clinica/interacciones` | Interacciones y duplicidades | Todos |
| `GET /api/validacion-clinica/evaluaciones/{folioReceta}` | Evaluaciones clínicas de una receta | Todos |
| `POST /api/validacion-clinica/prescripcion` | Dosis máxima, vía, alto riesgo y LASA | Serv, Farm, Sup |
| `POST /api/validacion-clinica/ajuste-posologico` | Sugerir ajuste por falla renal o hepática | Serv, Farm, Sup |
| `GET /api/validacion-clinica/ajuste-posologico/{folioAjuste}` | Consultar la sugerencia | Serv, Farm, Sup |
| `PUT /api/validacion-clinica/ajuste-posologico/{folioAjuste}/decision` | Aceptar o rechazar la sugerencia | Farm |
| `GET /api/validacion-clinica/reglas-interacciones`, `reglas-dosis-maximas`, `alertas-lasa` | Consultar reglas clínicas | Todos |
| `POST` y `PUT .../{id}` de esas tres rutas | Crear o editar reglas clínicas | Farm |
| `GET /api/alternativas-terapeuticas` | Alternativas con existencia de una clave | Serv, Farm, Resp |
| `GET /api/alternativas-terapeuticas/catalogo` | Catálogo de equivalencias | Serv, Farm, Resp |
| `POST /api/alternativas-terapeuticas/catalogo`, `PUT .../catalogo/{id}` | Crear o editar equivalencias | Farm |
| `POST /api/alternativas-terapeuticas/propuestas` | Proponer una alternativa al médico | Serv, Farm |
| `POST /api/alternativas-terapeuticas/propuestas/{folioPropuesta}/autorizar` | El médico autoriza la propuesta | Serv |
| `POST /api/reacciones-adversas` (`FAR-11`) | Registrar una sospecha de reacción adversa | Serv, Farm |
| `GET /api/reacciones-adversas/{folioSram}` (`FAR-12`) | Resultado de la evaluación | Serv, Farm |
| `PUT /api/reacciones-adversas/{folioSram}/evaluacion` | Evaluar la SRAM | Farm |

### Medicamentos controlados (CDU-13 y CDU-18)

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `POST /api/libro-control/asientos` | Asiento en el libro de narcóticos (no se edita ni se borra) | Resp |
| `GET /api/libro-control` | Consultar el libro | Resp, Sup |
| `POST /api/custodias` | Asignar custodio a una bóveda | Resp |
| `GET /api/custodias` | Consultar custodias | Resp, Sup |
| `POST /api/resguardos` | Resguardar un lote en bóveda | Resp, Sup |

### Inventario (CDU-15 a CDU-20, CDU-28, CDU-29 y CDU-31)

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `GET /api/medicamentos` (`FAR-1`) | Catálogo de medicamentos | Todos |
| `GET /api/medicamentos/cambios` | Cambios recientes del catálogo | Serv, Farm, Resp, Sup |
| `GET /api/medicamentos/administracion` | Catálogo con datos de administración | Farm, Resp |
| `POST /api/medicamentos`, `PUT /api/medicamentos/{id}` | Alta y edición de medicamentos | Farm, Resp |
| `GET /api/existencias` (`FAR-2`) | Cantidad disponible de una clave y sus alternativas | Todos |
| `POST /api/lotes/bloqueos` | Bloquear, retirar o liberar un lote | Sup |
| `GET /api/caducidades/semaforo` | Semáforo de caducidades | Serv, Aux, Farm, Sup |
| `POST`, `GET /api/cadena-frio/lecturas` | Lecturas de temperatura de red fría | Serv, Aux, Farm, Sup |
| `POST`, `GET /api/condiciones-ambientales/lecturas` | Temperatura y humedad ambiente | Todos |
| `POST /api/condiciones-ambientales/fotoproteccion` | Verificación de fotoprotección | Aux, Farm, Resp, Sup |
| `POST /api/bajas-tecnicas`, `GET /api/bajas-tecnicas/{folioBaja}` | Baja técnica con acta | Sup |
| `POST /api/auditorias-inventario`, `GET .../{folio}`, `POST .../{folio}/conteos` | Auditoría física ciega | Serv, Sup |
| `POST /api/traspasos-internos` | Traspaso entre almacenes | Serv, Aux, Farm, Sup |
| `POST /api/traspasos-internos/consumos-carro` | Consumo de carro rojo y su reposición | Serv, Aux, Farm, Sup |
| `GET /api/traspasos-internos/alertas-caducidad` | Lotes por caducar en subalmacenes | Serv, Aux, Farm, Sup |

### Abasto (CDU-21 a CDU-24 y CDU-26)

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `GET /api/requerimientos`, `GET .../{folioRequerimiento}` | Lo que Farmacia tiene que pedir | Todos |
| `GET /api/requerimientos/{folioRequerimiento}/seguimiento-almacen` | Estado de la solicitud en Almacén | Todos |
| `PUT /api/requerimientos/{folioRequerimiento}/estado` | Cambiar el estado del requerimiento | Aux, Sup |
| `POST /api/requerimientos/{folioRequerimiento}/envio` | Enviar el requerimiento a Almacén | Aux, Sup |
| `GET /api/bitacora-envios`, `GET .../{folio}` | Envíos a otros módulos | Serv, Aux, Farm, Sup |
| `POST /api/bitacora-envios/{folio}/transito`, `POST .../{folio}/acuse` | Marcar en tránsito y registrar el acuse | Serv, Aux, Farm, Sup |
| `POST /api/recepciones-lotes`, `GET .../{folioRecepcion}` | Recepción de lotes de Almacén | Serv, Aux, Sup |

### Estado de servicios

| Método y ruta | Para qué | Roles |
|---------------|----------|-------|
| `GET /api/estado-servicios` | Estado de las dos bases y de Seguridad, Almacén, Expediente y Trabajo Social, con su tiempo de respuesta. `?actualizar=true` revisa en ese momento en lugar de usar la última revisión | Aux, Farm, Resp, Sup |

Solo existe en la API interna. `MonitorServiciosWorker` revisa cada 30 segundos (`EstadoServicios:IntervaloSegundos`):
las bases con `CanConnect` (y en la réplica, `pg_is_in_recovery()`), y cada módulo en `Http` con un `GET` a su
`UrlBase` más `RutaSalud`. Cualquier código HTTP en menos de 3 segundos es `DISPONIBLE`; si no contesta, es
`SIN_RESPUESTA`; un módulo en `Simulado` no se llama y aparece `SIMULADO`. La respuesta no trae URLs ni secretos.

### Fuera de REST

- `GET /salud`: la API está arriba y alcanza la base (lo usa Docker). Sin autenticación.
- `/hubs/eventos` (SignalR), solo en la API interna: avisa en vivo cada registro nuevo de la bitácora intermodular.
  Requiere token (por encabezado, o `?access_token=` al abrir el WebSocket). El cliente escucha el mensaje `evento`:
  `{ bitacoraId, tipoOperacion, moduloOrigen, moduloDestino, referenciaId, fecha }`.
- `GET /api/demo/ultimos-folios`: solo en Development y en la API interna, con token. Los últimos folios que regresó
  la API, para los ejemplos de Swagger y de la web.

## Configuración

Las claves principales (la lista completa está en la [arquitectura § 9](../../docs/arquitectura.md#9-configuración-appsettings)):

| Clave | Para qué |
|-------|----------|
| `UseInMemoryDatabase` | `true` usa la base en memoria (por defecto en Development) |
| `SembrarDatosDemo` | Carga el catálogo de demostración al arrancar |
| `ConnectionStrings:WriteDatabase` / `ReadDatabase` | Base principal y réplica de lectura |
| `Jwt:Llave` | Llave común del hospital; vacía, usa la de desarrollo |
| `Api:Superficie` | `Interna` (por defecto) o `Intermodular` |
| `Modulos:<Modulo>:Modo` y `UrlBase` | `Simulado` o `Http` para Seguridad, Trabajo Social, Expediente y Almacén |
| `Modulos:<Modulo>:RutaSalud` | Ruta que revisa el estado de servicios (por defecto `/`) |
| `EstadoServicios:IntervaloSegundos` y `RevisionAutomatica` | Cada cuánto se revisan los servicios (30) y si se revisan solos (`true`) |
| `CuentaServicio:ClientId` y `ClientSecret` | Token de servicio que se pide a Seguridad |

La API escucha en `http://0.0.0.0:5109`, salvo que se defina `ASPNETCORE_URLS`.

## Pruebas

```bash
dotnet test tests/Farmacia.Dispensacion.UnitTests
```

Son 156 pruebas. Prueban los handlers y también endpoints completos con `WebApplicationFactory` y la base en memoria:
autenticación y roles, formato de errores del contrato, idempotencia, la persona del token y los ejemplos de Swagger.
`SuperficieApiTests` revisa qué rutas publica la API externa y `EstadoServiciosTests` los tres estados de un módulo
(con un servidor falso que contesta, otro que tarda y otro que rechaza la conexión).

Más detalle en la [arquitectura](../../docs/arquitectura.md) y en los [casos de uso](../../docs/casos-de-uso/README.md).
