# TAIH_Farmacias

Servicio de Farmacias (`FAR`) de Hospitalin TAI: dispensación de recetas, distribución hospitalaria, validación
clínica, medicamentos controlados, farmacovigilancia e inventario con red fría. Equipo 5.

Los 31 casos de uso tienen API e interfaz web.

| Pieza | Proyecto | Puerto |
|-------|----------|--------|
| **API interna**: la usa solo la web de Farmacia y tiene todos los endpoints | [`src/Farmacia.Dispensacion.Api`](src/Farmacia.Dispensacion.Api/README.md) con `Api__Superficie=Interna` | Sin puerto en el host (red Docker) |
| **API externa** (intermodular): la usan los otros módulos; solo deja pasar el contrato FAR | La misma imagen, con `Api__Superficie=Intermodular` | 5109 |
| Interfaz web (Razor Pages) | [`src/Farmacia.Web`](src/Farmacia.Web/README.md) | 5209 |
| **Base transaccional** (PostgreSQL primario): recibe todas las escrituras | [`Hospitalin.sql`](Hospitalin.sql) | 5432 |
| **Base réplica** (PostgreSQL en espera activa): solo lecturas, la copia el primario por streaming | La misma base, copiada con `pg_basebackup` | Sin puerto en el host (red Docker) |
| Contenedores (Docker Compose) | [`docker-compose.yml`](docker-compose.yml) | Seis servicios, dos redes |

## Observaciones de la revisión anterior

| Observación | Cómo quedó | Dónde verlo | PR |
|-------------|------------|-------------|----|
| Una API interna para el módulo y una externa para los demás | Dos contenedores de la misma API. La externa responde `404` a todo lo que no sea del contrato | `SuperficieApiMiddleware`, `docker-compose.yml` | #97, #100, #101 |
| Una base transaccional y otra réplica de solo lectura | Los commands escriben en el primario (`IWriteDbContext`) y las queries leen de la réplica (`IReadDbContext`) | `db/docker`, `docker-compose.yml` | #97 |
| Reporte de las dependencias que no se cumplieron | Qué pide Farmacia a cada módulo y qué le piden, con su estado y evidencia | [docs/dependencias.md](docs/dependencias.md) | #103 |
| Que no se vea lo que un perfil no puede usar | El menú, la portada, los formularios y los ejemplos solo muestran lo del rol; la pantalla de otro rol responde «No encontramos esta página» (`404`), igual que una que no existe | `Navegacion/Menu.cs`, `Seguridad/RolesWeb.cs` | #99, #101 |
| Reflejar la disponibilidad de los servicios | Indicador en la barra, panel **Sistema › Estado de servicios** y aviso en cada pantalla que depende de un módulo caído | `Salud/MonitorServicios.cs`, `Componentes/` de la web | #102 |

## Documentación

- [Arquitectura](docs/arquitectura.md): capas, CQRS, base de datos, qué datos sirve y recibe el módulo, seguridad, logs y configuración.
- [Integración](docs/integracion.md): rutas que publica la API externa, ejemplos de FAR-1, FAR-2, FAR-3, FAR-4 y FAR-6, y variables de integración local.
- [Dependencias](docs/dependencias.md): lo que Farmacia necesita de cada módulo y lo que le piden, qué se cumplió y qué no.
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

**Todo junto con Docker** (base transaccional y réplica, API interna y externa, y Web):

```bash
cp docker.env.example .env              # opcional: puertos, contraseña y ambiente
docker compose up --build
# Web: http://localhost:5209 · API externa: http://localhost:5109
```

Para comprobar las dos APIs y las dos bases:

```bash
curl -i http://localhost:5109/api/medicamentos       # 401: es del contrato, pide token
curl -i http://localhost:5109/api/libro-control      # 404: es interna, la API externa no la publica
docker compose exec db-replica psql -U postgres -d hospital_farmacia -tAc "select pg_is_in_recovery()"   # t: es réplica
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

**Estado de los servicios:** la barra de la web dice si todo está en línea y lleva a **Sistema › Estado de servicios**,
con las dos APIs, las dos bases y los módulos del hospital de los que depende Farmacia. Para ver una caída:
`docker compose stop db-replica` y, al pulsar **Actualizar** en el panel (o en menos de un minuto), la réplica aparece
«Sin respuesta». Ver
[Arquitectura § 13](docs/arquitectura.md#13-disponibilidad-de-los-servicios).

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
  abren solos ese folio. Cada perfil tiene ejemplos en todas las pantallas que puede abrir, solo de lo que puede
  hacer o consultar ahí: por ejemplo, el supervisor consulta el libro de narcóticos y el responsable sanitario
  registra sus asientos. Se apaga con `Demo:Ejemplos=false`; los ejemplos están en `wwwroot/js/ejemplos-demo.js`.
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
[sección 5 de la arquitectura](docs/arquitectura.md#5-datos-que-sirve-farmacia). Los otros módulos llaman solo a la
API externa (puerto 5109), que publica únicamente las rutas del contrato; la lista está en la
[guía de integración](docs/integracion.md#rutas-que-publica-la-api-externa).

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
`UrlBase` (como variable de entorno, `Modulos__Almacen__Modo=Http`). El detalle, con la rama y el commit de cada
módulo que se revisó, está en el [reporte de dependencias](docs/dependencias.md).

| Módulo | Para qué lo usa Farmacia | Estado al 15 de diciembre |
|--------|--------------------------|---------------------------|
| Seguridad (`Seguridad`) | Aceptar sus tokens y pedir el token de servicio (`CuentaServicio:ClientId` y `ClientSecret`) | Probada en local; falta que registren `far-backend` y la web y nos den los secretos. Ya publicó la ruta de auditoría, que Farmacia aún no usa |
| Trabajo Social (`TrabajoSocial`) | Vigencia de derechos y cédula del médico | Sus dos rutas existen y su script de integración ya llama a Farmacia; falta su dirección en el despliegue |
| Expediente (`Expediente`) | Resumen clínico para el ajuste de dosis | Edad y peso ya están en su `main`; no publica laboratorios |
| Almacén (`Almacen`) | Solicitar resurtido, seguirlo y confirmar la recepción | Sus rutas existen y aceptan `FARMACIA`; falta la cuenta de servicio de Farmacia |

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

Son 267 pruebas: 156 de la API (`tests/Farmacia.Dispensacion.UnitTests`) y 111 de la interfaz web
(`tests/Farmacia.Web.Tests`). Entre ellas, que la API externa publique solo las rutas del contrato, que cada perfil
reciba «No encontramos esta página» en las pantallas de otro rol y que el panel de estado marque un módulo caído.

## Equipo

| Integrante | Rama | Qué hizo |
|------------|------|----------|
| @BolstAlex | `feature/bolstalex` | Base de la solución y contratos `FAR-1` a `FAR-10`; casos de uso 01 a 10 y 27; pantallas de los casos 01 a 10; las dos APIs, la réplica y el Docker de dos superficies (#97, #100) |
| @AngelOrnelas16 | `feature/angelornelas16` | Estructura de la base (`Hospitalin.sql`); casos de uso 22 a 25 y 28 a 31; SSO de Seguridad en la web (#66); ejemplos por rol (#99) |
| @22041153ems | `feature/22041153ems` | Casos de uso 11 a 21 y 26; interfaz web y pantallas de los casos 11 a 31; CI, Docker Compose y avisos en tiempo real (#52, #87); API externa completa, pantallas ocultas por perfil, panel de estado y el reporte de dependencias (#101, #102, #103) |

La carga de cada quien, con issues y PRs, está en [docs/cargas](docs/cargas).
