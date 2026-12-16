# Reporte de dependencias con otros módulos

Estado de lo que Farmacia necesita de otros módulos y de lo que ellos necesitan de Farmacia, revisado el **15 de
diciembre de 2026** contra la rama más reciente de cada equipo. La revisión fue de solo lectura: se buscó en su
código la ruta, la cuenta o el dato que hace falta; no se ejecutó el código de nadie. Cada fila dice en qué rama y
commit se vio.

Para ver en vivo qué servicio contesta y cuál no, está la pantalla **Sistema › Estado de servicios** de la web
([cómo funciona](#cómo-se-ve-en-vivo)).

| Estado | Significa |
|--------|-----------|
| **Cumplida** | La ruta o el dato existe en su rama y coincide con lo que Farmacia manda o espera |
| **Parcial** | Existe, pero falta algo para usarla de verdad (una cuenta, un registro, un dato) |
| **No cumplida** | No existe, o el módulo que la debía llamar no la llama |
| **Sin probar** | Coincide en el código, pero nadie la ha corrido de punta a punta con los dos módulos levantados |

## Resumen: lo que no se cumplió

| # | Qué falta | De quién depende | Qué pasa en Farmacia | Contingencia de Farmacia |
|---|-----------|------------------|----------------------|--------------------------|
| 1 | Cuenta de servicio de Farmacia en Almacén (`Seguridad:CuentasServicio`) | Almacén | Con Almacén en `Http`, las solicitudes de resurtido no tendrían área ni permisos | El requerimiento queda pendiente y `RequerimientosWorker` lo reintenta; la recepción de lotes se hace con verificación física |
| 2 | Laboratorios renales y hepáticos en el resumen clínico | Expediente | El ajuste posológico no recibe TFG, creatinina, ALT, AST ni bilirrubina | El farmacéutico los captura en la pantalla; el despacho de medio de contraste queda pendiente de validación renal |
| 3 | Registro de `far-backend` y entrega de su secreto | Seguridad | Sin token de servicio de Seguridad, Expediente, Almacén y Trabajo Social rechazan las llamadas reales | Cada módulo sigue en `Simulado` hasta tener el secreto |
| 4 | Registro de la web de Farmacia para el inicio de sesión único | Seguridad | No se puede activar el SSO | Se entra con los usuarios locales; el SSO viene apagado |
| 5 | Enviar la pista de auditoría a `POST /api/bitacora/actividades` | **Farmacia** (Seguridad ya lo publicó el 13-dic) | Los eventos sensibles se quedan en `inventario.bitacora_intermodular` | Ya se guardan con fecha, usuario y referencia; falta mandarlos, y para eso hace falta el punto 3 |
| 6 | Llamadas a `FAR-8` y `FAR-9` | Imagenología y Banco de Sangre | El despacho de medios de contraste y hemoderivados solo se usa desde la web de Farmacia | Ninguna necesaria: el flujo completo funciona desde la web |
| 7 | Rutas del contrato que nadie llama todavía | CE, URG, HOS, QX, IMG, EXP | `FAR-5`, `FAR-10`, `FAR-11`, `FAR-12`, el acuse de envíos, la autorización de alternativas y los cambios del catálogo no tienen consumidor | Están publicadas en la API externa y se pueden probar desde Swagger |
| 8 | Configurar la URL real de Farmacia | Piso, Urgencias y Quirófano | Sus módulos llaman a Farmacia en modo simulado por defecto | En el despliegue integrado deben apuntar a `http://<farmacia>:5109` |

Lo que Farmacia corrigió de su lado el 15 de diciembre: cinco rutas que otros módulos deben llamar respondían `404`
en la API externa; ya están publicadas (PR #101, ver [rutas públicas](#rutas-que-publica-la-api-externa)).

## Lo que Farmacia pide a otros módulos

### Seguridad Informática (`SEG`)

Rama revisada: `features/develop`, commit `d5b7827` (13-dic).

| Qué necesita Farmacia | Endpoint | Para qué | Estado | Evidencia |
|-----------------------|----------|----------|--------|-----------|
| Llaves públicas para validar sus tokens RS256 | `GET /.well-known/jwks.json` | Aceptar tokens de Seguridad en la API | **Cumplida** | Probada con su módulo levantado en local |
| Token de servicio de `far-backend` (client credentials) | `POST /connect/token` | Llamar a Almacén, Expediente y Trabajo Social | **Parcial** | El endpoint existe. `far-backend` no viene sembrado: se registra con `scripts/registrar-aplicacion.ps1` en cada despliegue, y no nos han entregado el secreto |
| Roles de Farmacia | Catálogo de roles | Autorización en la API y en la web | **Cumplida** | Su repositorio tiene `FAR_AUXILIAR_FARMACIA`, `FAR_FARMACEUTICO`, `FAR_RESPONSABLE_SANITARIO` y `FAR_SUPERVISOR_FARMACIA`; Farmacia acepta los nombres con sufijo `_FARMACIA` |
| Inicio de sesión único (OIDC) de la web | `/connect/authorize`, `/.well-known/openid-configuration` | Entrar a la web con la cuenta del hospital | **Parcial** | Los endpoints existen; falta registrar la web de Farmacia como aplicación confidencial con sus URIs de retorno |
| Pista de auditoría (`SEG-1`) | `POST /api/bitacora/actividades` | Libro de narcóticos, bloqueos de lote, custodias y lecturas fuera de rango | **Parcial, pendiente de Farmacia** | `BitacoraExternaController` existe desde el 13-dic y pide token de servicio; Farmacia todavía no lo llama |

### Almacén General (`ALM`)

Rama revisada: `develop`, commit `e9972e1` (14-dic).

| Qué necesita Farmacia | Endpoint | Caso de uso | Estado | Evidencia |
|-----------------------|----------|-------------|--------|-----------|
| Crear la solicitud de resurtido | `POST /api/solicitudes-insumos` | 21, 23 | **Parcial** | La ruta existe y acepta `moduloOrigen` `FARMACIA` o `FAR`; falta la cuenta de Farmacia (fila de abajo) |
| Seguimiento de la solicitud | `GET /api/solicitudes-insumos/{folio}/seguimiento` | 24 | **Parcial** | `SeguimientoSolicitudesController`; depende de la cuenta |
| Comprobante de salida con los lotes | `GET /api/solicitudes-insumos/{folio}/comprobantes/{folioSalida}` | 26 | **Parcial** | `SeguimientoSolicitudesController`; depende de la cuenta |
| Acuse de la salida | `POST /api/salidas/{folioSalida}/acuse` | 26 | **Parcial** | `AcusesSalidasController`; depende de la cuenta |
| Cuenta de servicio de Farmacia con área y permisos | `Seguridad:CuentasServicio` en su configuración | 21, 23, 24, 26 | **No cumplida** | Solo hay cuentas para `urg-backend`, `urg-web` y `piso`, y la de Quirófano en `compose.quirofano.yaml` |
| Claves del cuadro básico de Farmacia en su catálogo | Datos semilla | 26 | **Sin probar** | No encontramos las claves de Farmacia en sus datos semilla, solo en un documento de ejemplo con Quirófano |

Farmacia ya manda `moduloOrigen` configurable (`Modulos:Almacen:ModuloOrigen=FARMACIA`) y, sin cuenta de
Seguridad, puede firmar su propio token con área y permisos (`Modulos:Almacen:AreaId`, `SolicitanteUuid` y
`Permisos`).

### Expediente Clínico (`EXP`)

Rama revisada: `main`, commit `1a5c823` (14-dic). El 13 de diciembre esto solo existía en su rama de features; desde
el 14 está en `main`.

| Qué necesita Farmacia | Endpoint | Caso de uso | Estado | Evidencia |
|-----------------------|----------|-------------|--------|-----------|
| Edad y peso del paciente (`EXP-4`) | `GET /api/pacientes/{pacienteUuid}/resumen-clinico` | 12, 27 | **Cumplida, sin probar** | `PacientesController`; `FAR` está en `Modulos.QueLeenResumen` y la respuesta trae `edadAnios` y `pesoKg`, los mismos nombres que lee `ExpedienteClient` |
| Laboratorios: TFG, creatinina, ALT, AST y bilirrubina | El mismo resumen u otra ruta | 12, 27 | **No cumplida** | `ResumenClinicoDto` no incluye laboratorios |
| Aceptar el token de Farmacia | Validación con el JWKS de Seguridad | 12, 27 | **Parcial** | Valida tokens de Seguridad: depende de que exista `far-backend` |

La ruta del resumen se puede cambiar sin tocar código con `Modulos:Expediente:RutaConsulta`.

### Trabajo Social (`TS`)

Rama revisada: `develop`, commit `6e09c65` (14-dic).

| Qué necesita Farmacia | Endpoint | Caso de uso | Estado | Evidencia |
|-----------------------|----------|-------------|--------|-----------|
| Vigencia de derechos del paciente | `GET /api/trabajo-social/pacientes/{id}/derechohabiencia` | 01, 02 | **Cumplida** | `TrabajoSocialPacientesController`. Su script `integracion/probar-modulos-hacia-ts.ps1` llama a `POST /api/derechos/validar` de Farmacia en el puerto 5109 y confirma en su bitácora que la consulta les llegó |
| Cédula del médico | `GET /api/personal/{personalUuid}` | 01, 02 | **Cumplida** | `PersonalController`; su `integracion/README.md` lista a Farmacia como consumidor de las dos rutas |
| Dirección en el despliegue integrado | URL | 01, 02 | **Parcial** | Solo conocemos la local (puerto 5080) |

## Lo que otros módulos piden a Farmacia

Los otros módulos solo llegan a la **API externa** (`api-intermodular`, puerto 5109). La API interna no tiene puerto
en el host.

| Módulo | Rama revisada | Qué llama hoy | Cómo apunta a Farmacia | Estado |
|--------|---------------|---------------|------------------------|--------|
| Consulta Externa (`CE`) | `main`, `1e296e4` (14-dic) | `FAR-1`, `FAR-2`, `FAR-3` | Variable `FARMACIA_URL`, obligatoria en su compose | **Cumplida, sin probar** |
| Urgencias (`URG`) | `develop`, `8eb5ff0` (14-dic) | `FAR-1` (por `claveMedicamento`), `FAR-3`, `FAR-4` | `ModulosExternos__Modulos__Farmacia__UsarHttp`: `false` en `.env.example`, `true` en `docker-compose.demo.yml` | **Parcial**: no llama `FAR-5`, `FAR-7`, `FAR-10` ni `FAR-11` |
| Piso Hospitalario (`HOS`) | `develop`, `f187e39` (14-dic) | `FAR-1`, `FAR-2`, `FAR-3`, `FAR-4`, `FAR-6`, `FAR-7` | `Modulos__Farmacia__Modo`: `Simulado` por defecto; URL `http://host.docker.internal:5109` | **Parcial**: no llama `FAR-5`, `FAR-10`, `FAR-11` ni la cancelación de dosis unitaria |
| Quirófano (`QX`) | `develop`, `8dd55e4` (14-dic) | `FAR-6` | `QX_URL_FARMACIA`, vacía en `.env.example`; por defecto usa su simulador | **Parcial**: no llama la conciliación del kit, `FAR-5`, `FAR-10` ni `FAR-11` |
| Imagenología (`IMG`) | `develop`, `d8cd2ca` (14-dic) | Nada | No configura Farmacia | **No cumplida**: no llama `FAR-8`, `FAR-9` ni `FAR-11` |
| Banco de Sangre (`BS`) | `develop`, `3e43f0f` (14-dic) | Nada | No configura Farmacia | **No cumplida**: no llama `FAR-8` ni `FAR-9` |
| Trabajo Social (`TS`) | `develop`, `6e09c65` (14-dic) | `POST /api/derechos/validar`, desde su script de integración | `http://localhost:5109` en el script | **Cumplida** para lo que prueba; no llama `FAR-1` ni `FAR-2` |
| Expediente (`EXP`) | `main`, `1a5c823` (14-dic) | Nada | No configura Farmacia | **No cumplida**: no consulta `FAR-12` |
| Almacén (`ALM`) | `develop`, `e9972e1` (14-dic) | Nada | No configura Farmacia | **No cumplida**: no consulta `FAR-1` |

### Rutas que publica la API externa

`SuperficieApiMiddleware` deja pasar en el puerto 5109 solo estas rutas; cualquier otra responde `404`. Todas, menos
`/salud` y `/api/auth/token`, piden token.

| Ruta | Contrato o caso de uso | ¿Alguien la llama hoy? |
|------|------------------------|------------------------|
| `POST /api/auth/token` | Token de desarrollo | Trabajo Social, en su script |
| `GET /api/medicamentos` | `FAR-1` | CE, URG, HOS |
| `GET /api/existencias` | `FAR-2` | CE, HOS |
| `POST /api/recetas` | `FAR-3` | CE, URG, HOS |
| `GET /api/recetas/{folioReceta}` | `FAR-4` | URG, HOS |
| `POST /api/derechos/validar` | Caso de uso 01 | Trabajo Social, en su script |
| `POST /api/solicitudes-urgentes` | `FAR-5` | Nadie |
| `POST /api/despachos-hospitalarios` | `FAR-6` | HOS, QX |
| `GET /api/despachos-hospitalarios/{folioDespacho}` | `FAR-7` | HOS |
| `POST /api/despachos-hospitalarios/{folioDespacho}/cancelar-snapshot` | Caso de uso 08 (Piso cancela el lote de dosis unitaria) · nueva el 15-dic | Nadie |
| `POST /api/despachos-hospitalarios/{folioDespacho}/conciliar-consumo` | Caso de uso 08 (el anestesiólogo concilia el kit) · nueva el 15-dic | Nadie |
| `POST /api/despachos-especializados` | `FAR-8` | Nadie |
| `GET /api/despachos-especializados/{folioDespacho}` | `FAR-9` | Nadie |
| `POST /api/devoluciones` | `FAR-10` | Nadie |
| `POST /api/reacciones-adversas` | `FAR-11` | Nadie |
| `GET /api/reacciones-adversas/{folioSram}` | `FAR-12` | Nadie |
| `POST /api/bitacora-envios/{folio}/acuse` | Caso de uso 22 (el módulo receptor acusa) · nueva el 15-dic | Nadie |
| `POST /api/alternativas-terapeuticas/propuestas/{folioPropuesta}/autorizar` | Caso de uso 25 (el médico autoriza) · nueva el 15-dic | Nadie |
| `GET /api/medicamentos/cambios` | Caso de uso 28 (los consumidores sondean el catálogo) · nueva el 15-dic | Nadie |
| `GET /salud` | Salud del contenedor | Docker y el panel de estado |

Se quedan solo en la API interna, porque las usa el personal de Farmacia desde la web: la conciliación de urgencias
(`POST /api/urgencias/{folio}/conciliar`), las lecturas de cadena de frío y de condiciones ambientales, el hub de
eventos (`/hubs/eventos`), el estado de servicios y los folios de demostración.

## Cómo se ve en vivo

La API interna revisa cada 30 segundos las dos bases de datos y los cuatro módulos de los que depende Farmacia, y la
web muestra el resultado (PR #102):

- **Indicador en la barra superior**, en todas las pantallas y para todos los perfiles: «Servicios en línea»,
  «Servicios en línea · N simulados» o «N servicios sin respuesta». Lleva al panel.
- **Panel Sistema › Estado de servicios:** una tabla para lo de Farmacia (API interna, API externa, base
  transaccional y réplica) y otra para los módulos del hospital (Seguridad, Almacén, Expediente y Trabajo Social),
  con estado, tiempo de respuesta y hora de la revisión. Se actualiza solo cada 30 segundos.
- **Aviso en cada pantalla que depende de un módulo caído**, con lo que pasa mientras tanto. Por ejemplo, en
  Recepción de lotes: «Almacén no responde: los requerimientos quedan pendientes y se reintentan, el seguimiento no se
  actualiza y la recepción de lotes solo se verifica físicamente».

| Estado | Cuándo |
|--------|--------|
| Disponible | Contestó en menos de 3 segundos, con cualquier código HTTP (no hay una ruta de salud común en el contrato) |
| Sin respuesta | Rechazó la conexión o no contestó en 3 segundos |
| Simulado | El módulo está en `Modo=Simulado`: no se le llama y Farmacia usa sus respuestas de ejemplo |

Hoy los cuatro módulos aparecen como **Simulado**, porque ninguno tiene todo lo que Farmacia necesita (resumen de
arriba). Al pasar uno a `Modulos:<Modulo>:Modo=Http`, el panel empieza a revisarlo. Si un módulo publica una ruta de
salud, se configura en `Modulos:<Modulo>:RutaSalud`.

## Qué falta para cerrar la integración

| Quién | Qué |
|-------|-----|
| Seguridad | Registrar `far-backend` y la web de Farmacia (con `http://<farmacia>:5209/signin-oidc` y `/signout-callback-oidc`) y entregar los secretos por un canal seguro |
| Almacén | Agregar la cuenta de Farmacia a `Seguridad:CuentasServicio`, con `ModuloOrigen` `FARMACIA` y los permisos `almacen.solicitudes.crear`, `almacen.solicitudes.seguimiento`, `almacen.solicitudes.recibir` y `almacen.catalogo.leer` |
| Expediente | Publicar los laboratorios (TFG, creatinina, ALT, AST y bilirrubina) en el resumen clínico o en otra ruta |
| Trabajo Social | Dar su dirección en el despliegue integrado |
| Imagenología y Banco de Sangre | Llamar a `FAR-8` y `FAR-9` |
| CE, URG, HOS y QX | Apuntar a `http://<farmacia>:5109` en modo real en el despliegue integrado |
| Farmacia | Mandar la pista de auditoría a `POST /api/bitacora/actividades` en cuanto tenga el token de `far-backend`, y correr el recorrido de punta a punta con cada módulo |
