# Arquitectura del Servicio de Farmacias

Este documento explica cómo está construido el módulo de Farmacias (`FAR`) de Hospitalin TAI, por qué se tomaron
esas decisiones y qué datos sirve y recibe el módulo. Las reglas entre módulos (formato JSON, tokens, puertos y
endpoints) vienen del contrato del hospital (`CONTRATO-HOSPITAL.md`), que comparten todos los equipos.

## 1. Vista general

```
  Navegador
     │  HTML (Razor Pages) · avisos en vivo por WebSocket (/hubs/notificaciones)
     ▼
Farmacia.Web :5209 ──HTTP──► API interna            ──┐
     ▲                       sin puerto en el host    │  escrituras
     └──── avisos ────────── /hubs/eventos            ├──────────────► PostgreSQL primario :5432
                                                      │                (transaccional)
Otros módulos ─────HTTP────► API externa :5109      ──┤                      │ WAL por streaming
                             solo el contrato FAR     │  lecturas            ▼
                                                      └──────────────► PostgreSQL réplica
                                                                       (hot standby, solo lectura)
```

- **Dos APIs** del mismo servicio y la misma imagen .NET:
  - `api-interna` atiende solo a Farmacia.Web dentro de la red Docker. Tiene todos los endpoints, los workers, el hub
    de eventos y la revisión de servicios.
  - `api-intermodular` (la **API externa**) publica en el puerto 5109 solo el contrato FAR y responde `404` a todo lo
    demás. Es la única que ven los otros módulos.
- **Una interfaz web** (`Farmacia.Web`, puerto 5209) para el personal de Farmacia. El navegador solo habla con la Web,
  y es el servidor de la Web el que llama a la API. El contrato lo pide así para evitar problemas de CORS: las vistas
  de un módulo solo llaman a la API de su propio módulo.
- **Dos bases de datos PostgreSQL:** el primario **transaccional**, que recibe todas las escrituras, y una **réplica**
  física en espera activa (hot standby) que recibe el WAL por streaming y solo acepta lecturas. Tienen el mismo
  esquema (`hospital_farmacia`) porque la réplica es una copia exacta del primario; si se intenta escribir en ella,
  PostgreSQL lo rechaza.

## 2. Límites de ejecución de la API

La propuesta inicial separaba el módulo en cuatro microservicios de negocio. Se conserva una sola base de código y
los cuatro dominios dentro de la API para que los flujos que requieren una transacción sigan siendo atómicos. En
Docker se ejecuta el mismo artefacto en dos contenedores con superficies de red distintas:

1. **La API externa** (`api-intermodular`) es la única publicada al host, en el puerto 5109. `SuperficieApiMiddleware`
   deja pasar solo `FAR-1` a `FAR-12`, las rutas que llaman otros módulos en los casos de uso 01, 08, 22, 25 y 28, la
   emisión de token y la salud. Todo lo demás responde `404`, también el hub de eventos. La lista completa está en la
   [guía de integración](integracion.md#rutas-que-publica-la-api-externa).
2. **La API interna** no publica puerto al host y solo la consume la Web dentro de Docker. Ahí viven los endpoints de
   operación del personal, los workers, el hub de eventos y el estado de servicios.
3. **Los otros módulos ven a Farmacia como una sola pieza.** Los endpoints `FAR-1` a `FAR-12` mezclan dominios
   (por ejemplo, una receta pasa por dispensación, validación clínica e inventario en la misma petición), así que
   separarlos obligaría a hacer llamadas entre servicios dentro de una misma transacción.
4. **Los dominios siguen separados dentro de la API**: cada uno tiene su esquema en la base y sus carpetas de
   features, así que se podría dividir más adelante sin rediseñar.

| Dominio | Esquema | Carpetas de `Application/Features` |
|---------|---------|------------------------------------|
| Dispensación | `dispensacion` | `Recetas`, `Resurtibles`, `Vales`, `Urgencias`, `Despachos`, `Devoluciones`, `Derechos` |
| Validación clínica | `validacion_clinica` | `ValidacionClinica`, `ReaccionesAdversas`, `CasosAsignados` (alternativas y reglas clínicas) |
| Medicamentos controlados | `controlados` | `LibroControl`, `CondicionesAmbientales` (custodias) |
| Catálogo e inventario | `inventario` | `Medicamentos`, `Existencias`, `Lotes`, `CadenaFrio`, `Caducidades`, `BajasTecnicas`, `RecepcionLotes`, `Requerimientos`, `CasosAsignados` (envíos, resurtido, catálogo, auditoría y reposición) |

## 3. Capas de la solución

```
src/
├── Farmacia.Dispensacion.Domain          Entidades, enums y excepciones de negocio. No depende de nada.
├── Farmacia.Dispensacion.Application     Casos de uso: commands, queries, validadores y handlers (MediatR).
├── Farmacia.Dispensacion.Infrastructure  EF Core (contextos, configuraciones), clientes HTTP de otros módulos, JWT.
├── Farmacia.Dispensacion.Api             Controladores REST, manejo de errores, workers en segundo plano.
└── Farmacia.Web                          Interfaz web (Razor Pages) que consume la API.
tests/
├── Farmacia.Dispensacion.UnitTests       Pruebas de la API (handlers y endpoints completos).
└── Farmacia.Web.Tests                    Pruebas de la interfaz web.
```

Las dependencias van hacia adentro: `Api → Infrastructure → Application → Domain`. Así la lógica de negocio
(Application y Domain) no conoce ni la base de datos ni HTTP, y se puede probar sola.

### CQRS con MediatR

Cada operación es un **command** (escribe) o una **query** (lee):

- Los commands usan `IWriteDbContext`, que apunta a la base principal.
- Las queries usan `IReadDbContext`, que apunta a la réplica de lectura y no rastrea cambios.

Esto permite repartir la carga: las consultas masivas (catálogo, existencias o el semáforo de caducidades) no
compiten con las transacciones de dispensación o de controlados.

Cada petición pasa por dos *pipeline behaviors* antes de llegar a su handler:

1. `ValidationBehavior`: corre los validadores de FluentValidation y responde `400 DATOS_INVALIDOS` si algo falla.
2. `LoggingBehavior`: registra qué command o query se ejecutó y cuánto tardó.

Todos los errores salen como una lista `errors` con `code`, `title`, `detail` y `status` (sección 3 del contrato),
también los que ASP.NET genera antes de llegar al handler:

| Situación | Respuesta |
|-----------|-----------|
| JSON mal formado, campo con tipo equivocado, falta el cuerpo o un parámetro obligatorio | `400 DATOS_INVALIDOS`, un error por campo |
| Ruta que no existe | `404 RECURSO_NO_ENCONTRADO` |
| Método que la ruta no acepta | `405 METODO_NO_PERMITIDO` |
| Cuerpo que no es `application/json` | `415 TIPO_CONTENIDO_NO_SOPORTADO` |
| Excepción no controlada | `500 ERROR_INTERNO` |

Los escriben `GlobalExceptionHandler` y `ErroresContrato` (`Api/Middleware`).

## 4. Base de datos

La estructura está en [`Hospitalin.sql`](../Hospitalin.sql): 4 esquemas y 33 tablas. El modelo de EF Core
(`Infrastructure/Persistence/Configurations`) mapea 29 de esas tablas con los mismos nombres de tabla y de columna.

| Esquema | Tablas |
|---------|--------|
| `dispensacion` | `recetas`, `detalles_receta`, `dispensaciones`, `detalles_dispensacion`, `vales`, `canjes_vales`, `despachos`, `detalles_despacho`, `devoluciones`, `detalles_devolucion`, `solicitudes_urgentes`, `validaciones_derecho` |
| `inventario` | `medicamentos`, `almacenes`, `lotes`, `existencias`, `movimientos_inventario`, `condiciones_almacenamiento`, `bitacora_intermodular`, `auditorias_inventario`, `detalles_auditoria_inventario`, `solicitudes_resurtido`* |
| `validacion_clinica` | `reglas_interacciones`, `reglas_dosis_maximas`, `alertas_lasa`, `evaluaciones_clinicas`, `reacciones_adversas`, `alternativas_terapeuticas` |
| `controlados` | `libro_control`, `custodias`, `movimientos_controlados`*, `auditorias_controlados`*, `detalles_auditoria`* |

\* Tablas que existen en la base pero no usa el código: el resurtido se registra como requerimiento (CDU-21) y la
auditoría física usa `inventario.auditorias_inventario`. Se pueden quitar o aprovechar más adelante.

**Pruebas y base en memoria.** Las pruebas usan EF Core InMemory con **el mismo modelo** (las mismas entidades y
configuraciones) que la API usa contra PostgreSQL. Así, lo que se prueba en memoria es una réplica del esquema real.
Cada prueba crea su propia base en memoria para que no se mezclen datos. La base en memoria no valida llaves
foráneas ni restricciones de SQL, por lo que la API también se probó contra PostgreSQL cargado con `Hospitalin.sql`.

## 5. Datos que sirve Farmacia

Todos usan el formato del contrato: `{ "data": { "type", "attributes" } }` y, en caso de error, una lista
`errors` con `code` y `detail` en español.

| Endpoint | Qué da | Lo usan |
|----------|--------|---------|
| `FAR-1` `GET /api/medicamentos` | Catálogo institucional de medicamentos (clave, genérico, presentación, vías, fracción controlada, red fría, alto riesgo) | CE, URG, HOS, QX, IMG, TS, ALM |
| `FAR-2` `GET /api/existencias` | Cantidad disponible de una clave (suma de sus lotes activos no caducados) y alternativas equivalentes con existencia | CE, URG, HOS, QX, TS |
| `FAR-3` `POST /api/recetas` | Recibe la receta y responde el resultado de la validación y del surtido | CE, URG, HOS |
| `FAR-4` `GET /api/recetas/{folioReceta}` | Estado de la receta, vales y entregas resurtibles | CE, URG, HOS |
| `FAR-5` `POST /api/solicitudes-urgentes` | Suministro urgente a carro de paro | URG, HOS, QX |
| `FAR-6` `POST /api/despachos-hospitalarios` | Dosis unitaria y kits quirúrgicos | HOS, QX |
| `FAR-7` `GET /api/despachos-hospitalarios/{folioDespacho}` | Estado del despacho hospitalario | HOS, QX, URG |
| `FAR-8` `POST /api/despachos-especializados` | Medios de contraste y hemoderivados | IMG, BS |
| `FAR-9` `GET /api/despachos-especializados/{folioDespacho}` | Estado del despacho especializado | IMG, BS |
| `FAR-10` `POST /api/devoluciones` | Devolución y conciliación de medicación no administrada | HOS, QX, URG |
| `FAR-11` `POST /api/reacciones-adversas` | Registro de sospecha de reacción adversa (SRAM) | CE, URG, HOS, QX, IMG |
| `FAR-12` `GET /api/reacciones-adversas/{folioSram}` | Resultado de la evaluación de la SRAM | CE, URG, HOS, QX, IMG, EXP |

Además, la API tiene endpoints internos que solo usa nuestra interfaz web: validación clínica, libro de
narcóticos, cadena de frío, condiciones ambientales, caducidades, bajas técnicas, recepción de lotes,
requerimientos, bitácora de envíos, auditoría física, traspasos, reglas clínicas, alternativas y administración del
catálogo. Se pueden consultar en Swagger (`/swagger`) en modo Development.

Como pide el contrato, los endpoints no reciben IDs de la base: la auditoría física y los traspasos aceptan el nombre
del almacén y la clave + número de lote (siguen aceptando los IDs por compatibilidad). Las únicas consultas que
regresan IDs son las de administración interna (`/api/medicamentos/administracion`, `/api/alternativas-terapeuticas/catalogo`
y las reglas clínicas), que solo usa Farmacia para editar sus propios registros.

## 6. Datos que recibe Farmacia

| De | Qué recibe | Para qué |
|----|------------|----------|
| Módulos clínicos (CE, URG, HOS, QX, IMG, BS) | Recetas, solicitudes urgentes, despachos, devoluciones y SRAM (a través de `FAR-3`, `FAR-5`, `FAR-6`, `FAR-8`, `FAR-10` y `FAR-11`). Piso Hospitalario puede mandar `PH` o `HOS`; se guarda como `HOS` | Dispensar, validar y registrar |
| Trabajo Social (`TS`) | Vigencia de derechos del paciente y datos del personal (cédula del médico) | Validar al paciente y al prescriptor |
| Expediente Clínico (`EXP`) | Resumen clínico del paciente: edad y peso. Hoy no incluye laboratorios renales ni hepáticos | Ajuste posológico (los laboratorios se capturan en la petición) |
| Almacén General (`ALM`) | Seguimiento de solicitudes de insumos, comprobantes de salida y lotes remitidos | Pedir resurtido y recibir lotes |
| Seguridad Informática (`SEG`) | Tokens JWT (RS256 propios de Seguridad, o con la llave común) y el registro de auditoría `SEG-1` (`POST /api/bitacora/actividades`, publicado por Seguridad el 13-dic; Farmacia todavía no lo llama) | Autenticación y pista de auditoría |

Qué se cumplió y qué no de cada una, con la rama y el commit revisados, está en el
[reporte de dependencias](dependencias.md).

**Integraciones.** Cada llamada a otro módulo está detrás de una interfaz (`IExternalClients`) con dos versiones:
una **simulada**, que responde los ejemplos del contrato, y una **HTTP**, que hace la llamada real. Cuál se usa
se decide en la configuración (`Modulos:<Modulo>:Modo`), así que si otro módulo cambia o no está disponible solo
se toca su cliente. Lo que Farmacia debe avisar a otros módulos (por ejemplo, eventos de SRAM o de lotes) queda
en `inventario.bitacora_intermodular` con su módulo destino y si ya hubo acuse de recibo.

## 7. Seguridad

- Autenticación con **JWT** firmado con la llave común del hospital (`Jwt:Llave`, HS256). Farmacia emite sus
  propios tokens en `POST /api/auth/token`, como permite el contrato.
- Con `Modulos:Seguridad:Modo=Http` la API acepta además los tokens **RS256** de Seguridad Informática y los valida
  con las llaves públicas de `Modulos:Seguridad:UrlBase`. Fuera de `Development` esa URL debe ser `https`.
- Seguridad dio de alta `FAR_AUXILIAR_FARMACIA` y `FAR_SUPERVISOR_FARMACIA`: valen igual que `FAR_AUXILIAR` y
  `FAR_SUPERVISOR`.
- Para llamar a Almacén, Expediente y Trabajo Social, si además hay `CuentaServicio:ClientSecret`, Farmacia pide su
  token de servicio a Seguridad (`POST /connect/token`). Si no, firma el suyo con la llave común.
- La interfaz web puede iniciar sesión con el inicio de sesión único de Seguridad (OpenID Connect) cuando
  `Seguridad:Sso:Habilitado=true`. Viene apagado: mientras Seguridad no registre la web, se entra con los usuarios
  locales de Development.
- Autorización por **rol** en cada controlador:

| Rol | Qué puede hacer |
|-----|-----------------|
| `FAR_AUXILIAR` | Ventanilla, recepción de lotes, lecturas de frío y de condiciones ambientales, requerimientos |
| `FAR_FARMACEUTICO` | Validación clínica, ajuste posológico, evaluación de SRAM |
| `FAR_RESPONSABLE_SANITARIO` | Libro de narcóticos y custodias |
| `FAR_SUPERVISOR` | Bloqueo de lotes, bajas técnicas y gestión de requerimientos |
| `SERVICIO` | Llamadas de otros módulos a los endpoints `FAR-*` |

- **Quién queda registrado.** La web pide un token por usuario con su `personalUuid`, que la API pone en el claim
  `personalUuid`. Al validar derechos, recibir y entregar recetas, conciliar urgencias y conciliar kits, la API
  registra a esa persona; si el token no lo trae (otro módulo con su cuenta, o un token de Seguridad), registra el
  sujeto del token (`sub`). La conciliación de un kit solo la acepta si esa persona es el anestesiólogo asignado.
- La API no redirige a https (regla del contrato para que los módulos se puedan llamar entre sí en la red local).

## 8. Logs y auditoría

- **Logs de ejecución:** `LoggingBehavior` registra cada command y query con su duración. `GlobalExceptionHandler`
  registra los errores no controlados y responde con el formato `errors` del contrato. Los workers
  (`SemaforoCaducidadesWorker`, `RequerimientosWorker` y `MonitorServiciosWorker`) registran cada corrida. Todo se escribe con `ILogger` en la
  consola; con Docker se consulta con `docker compose logs api-interna`, `docker compose logs api-intermodular` o `docker compose logs web`.
- **Pista de auditoría:** los movimientos sensibles (asientos del libro de narcóticos, SRAM, bloqueos de lotes,
  recepciones y lecturas fuera de rango) dejan
  un evento en `inventario.bitacora_intermodular`, listo para enviarse a Seguridad Informática por `SEG-1`
  (`POST /api/bitacora/actividades`). Seguridad ya lo publicó; Farmacia lo mandará cuando tenga el token de servicio de
  `far-backend` ([dependencias](dependencias.md)).

## 9. Configuración (`appsettings`)

.NET combina la configuración en este orden; cada fuente sobrescribe a la anterior:

1. `appsettings.json`: valores por defecto.
2. `appsettings.{Ambiente}.json` (`Development`, `Production`): valores de cada ambiente.
3. Variables de entorno, con `__` en lugar de `:`. Por ejemplo, `ConnectionStrings__WriteDatabase` o `Jwt__Llave`.

| Clave | Para qué |
|-------|----------|
| `UseInMemoryDatabase` | `true` usa la base en memoria (pruebas y demostración) |
| `SembrarDatosDemo` | Carga el catálogo de demostración al arrancar |
| `ConnectionStrings:WriteDatabase` / `ReadDatabase` | Base principal y réplica de lectura |
| `Jwt:Emisor`, `Jwt:Audiencia`, `Jwt:Llave` | Validación de tokens |
| `Api:Superficie` | `Interna` (por defecto) o `Intermodular`: qué API es este contenedor |
| `Modulos:<Modulo>:UrlBase` y `Modo` | URL de cada módulo y si se usa el cliente `Simulado` o `Http` |
| `Modulos:<Modulo>:RutaSalud` | Ruta que revisa el panel de estado (por defecto `/`) |
| `EstadoServicios:IntervaloSegundos`, `RevisionAutomatica` | Cada cuánto se revisan los servicios (30 s) y si se revisan solos (`true`) |
| `CuentaServicio:ClientId` y `ClientSecret` | Credenciales que entrega Seguridad para el token de servicio |
| `Modulos:Almacen:ModuloOrigen` | Código de origen que se manda a Almacén (por defecto `FAR`; Almacén espera `FARMACIA`) |
| `Seguridad:Sso:Habilitado`, `Authority`, `ClientId`, `ClientSecret` | Inicio de sesión único en la interfaz web (en `Farmacia.Web`; apagado por defecto) |
| `Api:TiempoReal` | En `Farmacia.Web`: escucha los eventos de la API y los reenvía al navegador (`true` por defecto) |
| `Api:UrlSaludExterna` | En `Farmacia.Web`: `/salud` de la API externa, para mostrarla en el panel (vacía, no aparece) |

Los secretos (contraseñas de base de datos y la llave JWT) no se suben al repositorio: en el servidor se ponen
como variables de entorno.

## 10. Integración continua y artefactos

- `actions.yml`: restaura, compila y corre las pruebas en cada pull request hacia `develop`, `staging` o `main`, y en
  cada push a esas ramas y a `feature/**`, `fix/**` y `hotfix/**`. Las ramas `chore/` y `docs/` se prueban solo al
  abrir su pull request. Es obligatorio que pase para poder fusionar en `develop`, `staging` y `main`.
- `actionsvariables.yml`: en cada push a `develop`, `staging` o `main` publica la API y la Web, genera su
  `appsettings.Production.json` con las variables del repositorio y sube el artefacto `farmacia-<rama>-<commit>`,
  que es el que se lleva al servidor para el despliegue.
- `validar-flujo-ramas.yml` y `seguimiento-cdu.yml`: aplican el flujo de ramas y mueven el estado de los issues
  (ver [flujo de ramas](flujo-de-ramas.md)).
- `actions.yml` también construye las imágenes de Docker (`docker compose build`), para que un Dockerfile roto se
  detecte en el pull request.

## 11. Avisos en tiempo real (SignalR)

Lo que una persona hace en Farmacia puede importarle a otra que tiene otra pantalla abierta: Almacén surtió y ya se
pueden canjear vales (CDU-24), se bloqueó un lote, hubo una lectura de frío fuera de rango. Esos movimientos ya
dejaban un registro en `inventario.bitacora_intermodular`; ahora además se avisan en vivo con **SignalR**
(WebSockets, con respaldo a Server-Sent Events o long polling si la red no permite WebSockets).

```
 Feature (command) ── agrega su registro a la bitácora ── SaveChanges / COMMIT
                                                               │
                                          PublicarBitacoraInterceptor (Infrastructure)
                                                               │  INotificadorEventos
                                                               ▼
                         API interna  /hubs/eventos  (JWT; solo la Web de Farmacia)
                                                               │
                                          RelevoEventosApi (servidor de la Web)
                                                               │  aviso legible + pantalla + roles destino
                                                               ▼
                         Web  /hubs/notificaciones  (cookie de sesión) ──► navegador: toast con "Ver" o "Actualizar"
```

- **Un solo punto de publicación.** `PublicarBitacoraInterceptor` es un interceptor de EF Core: toma los registros
  nuevos de la bitácora y los publica cuando ya son definitivos. Si el guardado ocurre dentro de
  `ExecuteInTransactionAsync`, espera al `COMMIT`; si hay `ROLLBACK`, no publica nada. Ninguna feature tuvo que
  cambiar, y una feature nueva que escriba en la bitácora avisa sola. Si publicar falla, se registra en el log y la
  operación sigue siendo exitosa.
- **Sin datos clínicos en el aviso.** El evento lleva tipo, módulos, referencia y fecha, no el `detalle` (que puede
  traer datos del paciente en SRAM o en el libro de narcóticos). Quien necesite el detalle lo consulta por GET con
  su propio token y rol.
- **El navegador solo habla con la Web**, como pide el contrato: la Web se conecta a la API con su token de servicio
  y reenvía cada evento. `DestinatariosEvento` lo traduce a un texto y a la pantalla del menú donde se ve, y lo manda
  solo a los roles que pueden abrir esa pantalla (por ejemplo, un bloqueo de lote solo le llega al supervisor).
- **No recarga sola.** Si el aviso es de la pantalla abierta, el toast ofrece **Actualizar**, para no perder lo que
  el usuario está capturando; si es de otra, ofrece **Ver**.
- **Token por query solo en los hubs.** Los navegadores no pueden mandar encabezados al abrir un WebSocket, así que
  la API acepta `?access_token=` únicamente en rutas que empiezan con `/hubs`.
- **Solo en la API interna.** Desde el PR #100 la API externa no publica el hub (responde `404`), porque el contrato
  no prevé avisos push entre módulos. Los otros módulos consultan el estado con el GET de su contrato (por ejemplo
  `FAR-4` o `FAR-7`), que es la fuente de verdad.

## 12. Contenedores (Docker)

`docker-compose.yml` levanta cinco servicios de larga duración y un trabajo de inicialización de replicación:

| Servicio | Imagen | Puerto | Notas |
|----------|--------|--------|-------|
| `db-primary` | `postgres:18` | 5432 (`FAR_PG_PUERTO`) | Carga `Hospitalin.sql`; transacciones y WAL |
| `db-replication-setup` | `postgres:18` | ninguno | Prepara cuenta y acceso de réplica; reutiliza también volúmenes PostgreSQL existentes |
| `db-replica` | `postgres:18` | sin puerto publicado | Se inicializa con `pg_basebackup`, sigue al primario y sirve lecturas |
| `api-interna` | `src/Farmacia.Dispensacion.Api/Dockerfile` | solo red Docker | Todos los endpoints; ejecuta los workers, la siembra de demostración, el hub de eventos y la revisión de servicios |
| `api-intermodular` | misma imagen | 5109 | Solo el contrato FAR, la emisión de token y la salud; no inicia workers, no siembra ni publica el hub; Swagger filtra rutas internas |
| `web` | `src/Farmacia.Web/Dockerfile` | 5209 | Consume la API interna, escucha su hub de eventos y revisa la salud de la API externa para el panel |

Hay dos redes. `red-interna` une a la Web, la API interna y las dos bases. `red-intermodular` une a la API externa,
la Web, las dos bases y la preparación de la réplica. La API externa no comparte red con la interna.

- Los Dockerfile son de dos etapas: se compila con la imagen del SDK de .NET 10 y se ejecuta con la de ASP.NET, como
  usuario sin privilegios (`app`).
- Cada contenedor tiene health check contra `GET /salud`; el de la API también comprueba la conexión a la base.
- La API escribe en `db-primary` y consulta `db-replica`; esta es una réplica física en espera activa y de solo lectura. Las variables se ajustan en `.env`
  (ver `docker.env.example`); las de otros módulos se toman de `farmacia-integracion.env` si existe. Dentro del
  contenedor `localhost` es el propio contenedor: para llegar a un módulo que corre en tu máquina usa
  `http://host.docker.internal:<puerto>`.

## 13. Disponibilidad de los servicios

La web dice en todo momento qué servicios contestan, para que el personal sepa por qué una pantalla no puede
completar algo (PR #102).

```
 MonitorServiciosWorker (API interna, cada 30 s)
   ├─ base transaccional y réplica: CanConnect, máximo 3 s; en la réplica, además, pg_is_in_recovery()
   └─ Seguridad, Almacén, Expediente y Trabajo Social: GET a su UrlBase + RutaSalud, máximo 3 s
                     │
       GET /api/estado-servicios (roles de Farmacia; no está en la API externa)
                     │
 EstadoServiciosService (Web, caché de 15 s) ─ agrega la API interna y, con Api:UrlSaludExterna, la externa
                     │
   indicador en la barra · panel Sistema › Estado de servicios · aviso en cada pantalla afectada
```

| Estado | Cuándo |
|--------|--------|
| `DISPONIBLE` | Contestó a tiempo. En un módulo cuenta cualquier código HTTP, porque el contrato no define una ruta de salud común |
| `SIN_RESPUESTA` | Rechazó la conexión, falló o no contestó en 3 segundos |
| `SIMULADO` | El módulo está en `Modo=Simulado`: no se le llama |

- **Para todos los perfiles.** El indicador y el panel los ve cualquier rol de Farmacia; la respuesta no trae URLs ni
  secretos.
- **Aviso por pantalla.** Cada pantalla declara de qué módulos depende y, si alguno no responde, explica qué pasa
  mientras tanto: Trabajo Social en Vigencia de derechos y Recetas y ventanilla; Almacén en Recetas y ventanilla,
  Recetas resurtibles, Vales, Urgencias (Carro rojo), SDU y kits quirúrgicos, Medios de contraste y hemoderivados,
  Requerimientos y Recepción de lotes; Expediente en Medios de contraste y hemoderivados y en Ajuste posológico. Si un módulo está en `Http` y Seguridad no responde, Seguridad también aparece, porque sin ella no hay
  token de servicio.
- **Si la API interna se cae,** la web la marca «Sin respuesta» y deja los demás como «Sin datos».
- **Configuración:** `EstadoServicios:IntervaloSegundos` (de 5 a 3600; 30 por defecto),
  `EstadoServicios:RevisionAutomatica` y `Modulos:<Modulo>:RutaSalud` en la API; `Api:UrlSaludExterna` en la Web.
- Las dependencias que todavía no se cumplen están en el [reporte de dependencias](dependencias.md).
