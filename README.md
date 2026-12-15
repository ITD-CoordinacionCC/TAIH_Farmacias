# TAIH_Farmacias

Servicio de Farmacias (`FAR`) de Hospitalin TAI: dispensación de recetas, distribución hospitalaria, validación
clínica, medicamentos controlados, farmacovigilancia e inventario con red fría. Equipo 5.

Los 31 casos de uso tienen API e interfaz web.

| Pieza | Proyecto | Puerto |
|-------|----------|--------|
| API REST interna e intermodular (mismo servicio .NET 10) | [`src/Farmacia.Dispensacion.Api`](src/Farmacia.Dispensacion.Api/README.md) | Interna: red Docker · Intermodular: 5109 |
| Interfaz web (Razor Pages) | [`src/Farmacia.Web`](src/Farmacia.Web/README.md) | 5209 |
| Base de datos (PostgreSQL primario + réplica física) | [`Hospitalin.sql`](Hospitalin.sql) | primario: 5432 · réplica: red Docker |
| Contenedores (Docker Compose) | [`docker-compose.yml`](docker-compose.yml) | cinco servicios |

## Documentación

- [Arquitectura](docs/arquitectura.md): capas, CQRS, base de datos, qué datos sirve y recibe el módulo, seguridad, logs y configuración.
- [Integración](docs/integracion.md): ejemplos observados en la API para FAR-1, FAR-2, FAR-3, FAR-4 y FAR-6, y variables de integración local.
- [API](src/Farmacia.Dispensacion.Api/README.md): todos los endpoints por grupo, con los roles que los pueden usar.
- [Interfaz web](src/Farmacia.Web/README.md): usuarios de prueba, pantallas de cada rol y configuración.
- [Casos de uso](docs/casos-de-uso/README.md): los 31 CDU con su responsable, issue y estado.
- [Flujo de ramas](docs/flujo-de-ramas.md): ramas, pull requests, commits y workflows.
- Carga de trabajo de cada integrante en [docs/cargas](docs/cargas).

## Requisitos

- .NET SDK 10
- PostgreSQL 16 o superior (opcional; en modo Development la API usa una base en memoria)
- Docker con Compose (opcional; levanta todo junto sin instalar .NET ni PostgreSQL)

## Cómo levantarlo

**Todo junto con Docker** (PostgreSQL primario y réplica, API interna e intermodular y Web):

```bash
cp docker.env.example .env              # opcional: puertos, contraseña y ambiente
docker compose up --build
# Web: http://localhost:5209 · API intermodular: http://localhost:5109
```

La base se carga solo la primera vez. Para empezar de cero: `docker compose down -v`. Si ya tienes PostgreSQL
en el puerto 5432, cambia `FAR_PG_PUERTO` en `.env`. En Development, Swagger de la API intermodular documenta
solo los endpoints públicos FAR. Detalles en [Arquitectura § 12](docs/arquitectura.md#12-contenedores-docker).

**API con base en memoria** (modo Development, con datos de demostración):

```bash
dotnet run --project src/Farmacia.Dispensacion.Api
# http://localhost:5109/swagger
```

**API con PostgreSQL:**

```bash
createdb hospital_farmacia
psql -d hospital_farmacia -f Hospitalin.sql

export UseInMemoryDatabase=false
export SembrarDatosDemo=true            # opcional: carga el catálogo de demostración
export ConnectionStrings__WriteDatabase="Host=localhost;Database=hospital_farmacia;Username=<usuario>;Password=<contraseña>"
export ConnectionStrings__ReadDatabase="$ConnectionStrings__WriteDatabase"
dotnet run --project src/Farmacia.Dispensacion.Api
```

`Hospitalin.sql` es un volcado de PostgreSQL 18. En la versión 16, `psql` muestra errores por
`transaction_timeout` y, si no existe el rol `postgres`, por cada `OWNER TO postgres`. No impiden la carga:
las tablas se crean igual.

Para bases de datos creadas antes de estos cambios, aplicar la migración aditiva sin borrar el volumen:

```bash
psql -d hospital_farmacia -f db/migrations/20261213_cdu_acceptance_columns.sql
```

**Interfaz web** (con la API ya levantada):

```bash
dotnet run --project src/Farmacia.Web
# http://localhost:5209
```

En modo Development hay un usuario de prueba por rol: ver el [README de la web](src/Farmacia.Web/README.md).

**Avisos en tiempo real:** con la API y la web levantadas, lo que se registra en la bitácora intermodular (vales
listos para canje, bloqueos de lotes, alertas de frío, recepciones…) aparece como aviso en las pantallas abiertas de
los roles a los que les toca, por WebSockets (SignalR). Ver [Arquitectura § 11](docs/arquitectura.md#11-avisos-en-tiempo-real-signalr).

### Ejemplos listos para la demostración

Solo en modo Development:

- **Swagger** trae cada endpoint con un ejemplo que funciona contra los datos de demostración, el botón
  **Authorize** para pegar el token y, en las rutas con folio, el último folio que regresó la API (recarga la página
  después de crear algo). Las instrucciones están arriba de la lista de endpoints. Los ejemplos viven en
  `src/Farmacia.Dispensacion.Api/Swagger/ejemplos-swagger.json`.
- **La web** muestra un botón **Ejemplos** abajo a la derecha. Llena el formulario de la pantalla, dice qué botón
  pulsar y qué resultado esperar; los que necesitan un folio (entregar la última receta, canjear el último vale…)
  abren solos ese folio. Se apaga con `Demo:Ejemplos=false`; los ejemplos están en `wwwroot/js/ejemplos-demo.js`.
- **Datos extra:** al arrancar la API se agregan una insulina NPH con existencia (alternativa de la glargina, que no
  tiene), epinefrina en Farmacia Central y dos lotes por caducar, para que el semáforo muestre rojo y amarillo.

### Recorrido de prueba

Un recorrido de unos diez minutos por la dispensación y la distribución, en la web y con la base en memoria. Cada
paso usa un ejemplo del botón **Ejemplos** de la pantalla: elige el ejemplo, pulsa el botón que indica y compara con
el resultado. La contraseña de todos los usuarios es `Farmacia2026!`.

1. Levanta todo con `docker compose up --build` (o la API y la web con `dotnet run`) y abre `http://localhost:5209`.
2. Entra como **`auxiliar`**.

| # | Pantalla | Ejemplo | Resultado esperado |
|---|----------|---------|--------------------|
| 1 | Dispensación › Vigencia de derechos | Paciente con derechos vigentes | `Autorizado`, cobertura `DERECHOHABIENTE_IMSS` |
| 2 | Dispensación › Recetas y ventanilla | Receta ordinaria (paracetamol) | Folio `FAR-REC-…` en «Lista para recoger» |
| 3 | Dispensación › Recetas y ventanilla | Entregar la última receta | La receta pasa a «Entregada» |
| 4 | Dispensación › Recetas y ventanilla | Receta de insulina glargina (genera vale) | «Parcial con vale» y un vale `FAR-VAL-…` |
| 5 | Abasto › Recepción de lotes | Recibir 15 plumas de insulina glargina | El lote entra al inventario |
| 6 | Dispensación › Vales por desabasto | Canjear el último vale | El vale pasa de «Pendiente» a «Canjeado» |
| 7 | Dispensación › Recetas y ventanilla | Receta resurtible de metformina (3 entregas) | Primera entrega apartada; siguiente en 30 días |
| 8 | Dispensación › Recetas resurtibles | Intentar la siguiente entrega antes de tiempo | Rechazo con la fecha programada de la siguiente entrega |
| 9 | Distribución › Urgencias (Carro rojo) | Epinefrina urgente al carro rojo | Folio `FAR-URG-…` «Despachado», con precinto pendiente |
| 10 | Distribución › Urgencias (Carro rojo) | Sin ejemplo: captura un precinto y su hora de apertura y pulsa **Cerrar conciliación de trazabilidad** | La trazabilidad queda conciliada |
| 11 | Distribución › SDU y kits quirúrgicos | Kit quirúrgico con propofol y morfina | Orden `FAR-DSP-…` en preparación |
| 12 | Distribución › SDU y kits quirúrgicos | Confirmar salida del último despacho | El kit queda «Despachado» |
| 13 | Distribución › SDU y kits quirúrgicos | Conciliar el último kit | El consumo de morfina queda conciliado contra la hoja transoperatoria |
| 14 | Distribución › Devoluciones | Devolución de paracetamol sellado | Folio `FAR-DEV-…`; el empaque íntegro reingresa al inventario |

3. Sal y entra como **`farmaceutico`**: en Validación clínica › Validar prescripción, el ejemplo «Morfina oral a
   dosis alta» muestra las alertas de vía, dosis máxima, alto riesgo y LASA.

El kit de la demo se asigna al usuario `auxiliar` como anestesiólogo, porque solo el anestesiólogo asignado puede
conciliarlo y la web no tiene un usuario de anestesiología. Las demás pantallas también traen ejemplos; cada uno
indica con qué usuario hacerlo y, si depende de otro, en qué orden.

## Usar la API desde otro módulo

Los servicios para otros módulos van de `FAR-1` a `FAR-12`. La lista completa, con quién usa cada uno, está en la
[sección 5 de la arquitectura](docs/arquitectura.md#5-datos-que-sirve-farmacia).

**1. Pedir el token:**

```bash
curl -X POST http://<ip-de-farmacia>:5109/api/auth/token \
  -d client_id=<tu-modulo> -d client_secret=<secreto>
```

El token llega en `data.attributes.accessToken` y se manda en `Authorization: Bearer <token>`. `client_secret` es
obligatorio, pero en esta versión no se compara contra un valor registrado. También se aceptan los tokens de
Seguridad Informática cuando esa integración está activada.

**2. Consultar el catálogo (`FAR-1`):** `GET /api/medicamentos?busqueda=paracetamol`

```json
{
  "data": {
    "type": "medicamentos",
    "attributes": [
      {
        "claveMedicamento": "010000010400",
        "nombreGenerico": "Paracetamol",
        "denominacionGenerica": "Paracetamol",
        "concentracion": "500 mg",
        "presentacion": "Tableta",
        "viasAdministracion": ["ORAL"],
        "grupoTerapeutico": "Analgesia",
        "esControlado": false,
        "fraccionControlado": null,
        "requiereRedFria": false,
        "altoRiesgo": false,
        "activo": true
      }
    ]
  }
}
```

La lista va dentro de `data.attributes`. Las claves se pueden mandar con o sin puntos y siempre se devuelven sin
ellos.

**3. Enviar una receta (`FAR-3`):** `POST /api/recetas`

```json
{
  "data": {
    "type": "receta",
    "attributes": {
      "moduloOrigen": "CE",
      "folioReferencia": "CE-REC-2026-000001",
      "pacienteUuid": "7f1c2a90-5b3e-4d21-9a8c-0e6f4b2d1a33",
      "medicoPersonalUuid": "afcfc87c-6389-4d72-8916-a13ec498d5b3",
      "cedulaMedico": "1234567",
      "tipoReceta": "ORDINARIA",
      "alergiasValidadasExpediente": true,
      "fechaEmision": "2026-12-10T10:00:00",
      "partidas": [
        {
          "claveMedicamento": "010.000.0104.00",
          "dosis": "500 mg",
          "viaAdministracion": "ORAL",
          "frecuenciaHoras": 8,
          "duracionDias": 5,
          "cantidadSolicitada": 1
        }
      ]
    }
  }
}
```

- `fechaEmision` va en hora local, sin `Z`, y debe ser la fecha y hora en que se emitió la receta: una ordinaria se
  rechaza pasadas 72 horas y una resurtible pasados 90 días. Si copias el ejemplo, cámbiala por la fecha actual.
- Hace falta `medicoPersonalUuid`; Trabajo Social confirma la cédula profesional y los derechos antes del surtido.
- `tipoReceta` es `ORDINARIA` o `RESURTIBLE`; la resurtible lleva además `entregasAutorizadas` (de 2 a 6).
- Responde `201` con `folioReceta`, `estado`, `foliosVales`, `observacionesClinicas` y `motivoRechazo`. Si se repite
  el mismo `moduloOrigen` y `folioReferencia`, responde `200` con la receta ya registrada.

Los errores llegan en una lista `errors` con `code` y `detail`.

## Integración con otros módulos

Todas las llamadas salientes vienen **simuladas**. Cada módulo se activa en `Modulos:<Modulo>` con `Modo=Http` y su
`UrlBase` (como variable de entorno, `Modulos__Almacen__Modo=Http`).

| Módulo | Para qué lo usa Farmacia | Estado de la conexión real |
|--------|--------------------------|----------------------------|
| Seguridad (`Seguridad`) | Aceptar sus tokens y pedir el token de servicio (`CuentaServicio:ClientId` y `ClientSecret`) | Probada con su módulo levantado en local; falta el registro en su ambiente |
| Trabajo Social (`TrabajoSocial`) | Vigencia de derechos y cédula del médico (con el token de servicio de Seguridad) | Sin probar |
| Expediente (`Expediente`) | Resumen clínico para el ajuste de dosis (no incluye laboratorios) | Sin probar |
| Almacén (`Almacen`) | Solicitar resurtido, seguirlo y confirmar la recepción | Sin probar. Almacén espera `Modulos__Almacen__ModuloOrigen=FARMACIA` |

El SSO OIDC de Seguridad está disponible en la Web, apagado por defecto para conservar el acceso local de Development.

## Fuera de desarrollo

- Definir `Jwt__Llave` con la llave compartida del hospital. Si va vacía, la API usa la llave de desarrollo que está
  en el código.
- Definir `ConnectionStrings__WriteDatabase` y `ConnectionStrings__ReadDatabase`.
- Configurar en la web `Api__ClientSecret` y sus usuarios ([detalle](src/Farmacia.Web/README.md#configuración)).
- Cada push a `develop`, `staging` o `main` genera el paquete de despliegue `farmacia-<rama>-<commit>`. Las URL y los
  modos de ese paquete salen de las variables del repositorio `FAR_URL_*` y `FAR_MODO_*`.

El resto de las claves está en la [sección 9 de la arquitectura](docs/arquitectura.md#9-configuración-appsettings).

## Pruebas

```bash
dotnet test TAIH_Farmacias.sln
```

Hay pruebas de la API (`tests/Farmacia.Dispensacion.UnitTests`) y de la interfaz web (`tests/Farmacia.Web.Tests`).

## Equipo

| Integrante | Rama |
|------------|------|
| @22041153ems | `feature/22041153ems` |
| @BolstAlex | `feature/bolstalex` |
| @AngelOrnelas16 | `feature/angelornelas16` |
