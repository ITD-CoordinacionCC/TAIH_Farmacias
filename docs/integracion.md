# Integración de Farmacia

Ejemplos de los contratos públicos FAR-1, FAR-2, FAR-3, FAR-4 y FAR-6, capturados el 11 de diciembre de 2026 al
llamar la API en modo Development con base de datos en memoria. Los UUID, folios y datos son demostrativos; la API
genera folios distintos en cada ejecución. No usar estos valores con pacientes reales.

## Qué API usan los otros módulos

Farmacia corre dos APIs con la misma imagen. Los otros módulos usan **solo la API externa** (`api-intermodular`,
`http://<farmacia>:5109`). La API interna no tiene puerto en el host: es solo para la web de Farmacia. La API externa
publica únicamente las rutas de abajo; cualquier otra responde `404`.

## Rutas que publica la API externa

Todas piden `Authorization: Bearer <token>`, menos `/api/auth/token` y `/salud`.

| Ruta | Contrato o caso de uso | La usan |
|------|------------------------|---------|
| `POST /api/auth/token` | Token de desarrollo | Cualquier módulo, sin token de Seguridad |
| `GET /api/medicamentos` | `FAR-1` | CE, URG, HOS, QX, IMG, TS, ALM |
| `GET /api/existencias` | `FAR-2` | CE, URG, HOS, QX, TS |
| `POST /api/recetas` | `FAR-3` | CE, URG, HOS |
| `GET /api/recetas/{folioReceta}` | `FAR-4` | CE, URG, HOS |
| `POST /api/derechos/validar` | Caso de uso 01 | Módulos que quieren validar derechos antes de recetar |
| `POST /api/solicitudes-urgentes` | `FAR-5` | URG, HOS, QX |
| `POST /api/despachos-hospitalarios` | `FAR-6` | HOS, QX |
| `GET /api/despachos-hospitalarios/{folioDespacho}` | `FAR-7` | HOS, QX, URG |
| `POST /api/despachos-hospitalarios/{folioDespacho}/cancelar-snapshot` | Caso de uso 08: cancelar un lote de dosis unitaria | HOS |
| `POST /api/despachos-hospitalarios/{folioDespacho}/conciliar-consumo` | Caso de uso 08: el anestesiólogo concilia el kit | QX |
| `POST /api/despachos-especializados` | `FAR-8` | IMG, BS |
| `GET /api/despachos-especializados/{folioDespacho}` | `FAR-9` | IMG, BS |
| `POST /api/devoluciones` | `FAR-10` | HOS, QX, URG |
| `POST /api/reacciones-adversas` | `FAR-11` | CE, URG, HOS, QX, IMG |
| `GET /api/reacciones-adversas/{folioSram}` | `FAR-12` | CE, URG, HOS, QX, IMG, EXP |
| `POST /api/bitacora-envios/{folio}/acuse` | Caso de uso 22: el módulo que recibe un envío lo acusa | HOS, QX, URG, IMG, BS |
| `POST /api/alternativas-terapeuticas/propuestas/{folioPropuesta}/autorizar` | Caso de uso 25: el médico autoriza la alternativa | CE, URG, HOS |
| `GET /api/medicamentos/cambios?desde={fecha}` | Caso de uso 28: cambios del catálogo | Los mismos que `FAR-1` |
| `GET /salud` | Salud del contenedor | Docker y el panel de estado |

Las cinco rutas de los casos de uso 08, 22, 25 y 28 se agregaron el 15 de diciembre (PR #101): antes la API externa
las respondía con `404`. Quién las llama de verdad hoy está en el [reporte de dependencias](dependencias.md).

## Levantar la API de prueba

Desde la raíz del repositorio:

```powershell
dotnet run --project src/Farmacia.Dispensacion.Api
```

La API escucha en `http://localhost:5109`; Swagger está en `http://localhost:5109/swagger`. Así arranca como API
interna, con todas las rutas. Para probar exactamente lo que ven los otros módulos, usa Docker (la API externa queda en
el mismo puerto) o arráncala con `Api__Superficie=Intermodular`.

Para las consultas de ejemplo se pidió un token de desarrollo:

```powershell
$tokenRespuesta = Invoke-RestMethod -Method Post -Uri http://localhost:5109/api/auth/token `
  -ContentType 'application/x-www-form-urlencoded' -Body @{ client_id = 'farmacia'; client_secret = 'demo' }
$token = $tokenRespuesta.data.attributes.accessToken
$headers = @{ Authorization = "Bearer $token" }
```

Este endpoint y la cuenta de ejemplo son para Development. En un ambiente integrado, el cliente debe usar el token
emitido por Seguridad Informática y guardarlo como secreto. En todas las llamadas siguientes se manda
`Authorization: Bearer <access_token>`.

## FAR-1 — Buscar medicamento

```http
GET /api/medicamentos?busqueda=paracetamol
```

Respuesta observada:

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

La búsqueda usa `?busqueda=`; la colección está en `data.attributes`. Las claves se aceptan con o sin puntos y se
responden sin puntos.

## FAR-2 — Consultar existencias

```http
GET /api/existencias?claveMedicamento=010.000.0104.00
```

Respuesta observada:

```json
{
  "data": {
    "type": "existencia",
    "attributes": {
      "claveMedicamento": "010000010400",
      "disponible": true,
      "cantidadDisponible": 200,
      "alternativas": []
    }
  }
}
```

`alternativas` lista las equivalencias activas del catálogo de alternativas terapéuticas que tienen existencia
(`claveMedicamento`, `nombreGenerico`, `cantidadDisponible`). Con los datos de demostración llega vacía hasta que un
farmacéutico registra una equivalencia.

## FAR-3 — Enviar receta

```http
POST /api/recetas
Content-Type: application/json
```

```json
{
  "data": {
    "type": "receta",
    "attributes": {
      "moduloOrigen": "CE",
      "folioReferencia": "DOC-CE-20261211-001",
      "pacienteUuid": "7f1c2a90-5b3e-4d21-9a8c-0e6f4b2d1a33",
      "medicoPersonalUuid": "afcfc87c-6389-4d72-8916-a13ec498d5b3",
      "cedulaMedico": "1234567",
      "cedulaTrabajoSocial": "TS-2026-00412",
      "tipoReceta": "ORDINARIA",
      "alergiasValidadasExpediente": true,
      "fechaEmision": "2026-12-11T09:00:00",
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

La respuesta observada fue HTTP `201 Created`:

```json
{
  "data": {
    "type": "receta",
    "attributes": {
      "folioReceta": "FAR-REC-261211-B4C5D9FD",
      "estado": "LISTA_PARA_RECOGER",
      "foliosVales": [],
      "observacionesClinicas": [],
      "motivoRechazo": null
    }
  }
}
```

`medicoPersonalUuid` es obligatorio: Farmacia consulta a Trabajo Social y verifica que la cédula recibida coincida
con la asociada al UUID. Antes de reservar, consulta la vigencia del paciente; una respuesta vencida o una
indisponibilidad del servicio bloquea el surtido y deja auditoría con el usuario del token, hora y resultado.
`tipoReceta` acepta `ORDINARIA` o `RESURTIBLE`; esta última también necesita `entregasAutorizadas` entre 2 y 6
y puede indicar `intervaloResurtidoDias` (predeterminado: 30). `fechaEmision` se envía como hora local sin sufijo `Z`
y debe ser la de emisión real: una receta ordinaria con más de 72 horas, o una resurtible con más de 90 días, se
registra como `RECHAZADA` con su `motivoRechazo`. Para repetir este ejemplo, cambia la fecha por la actual.
Repetir la misma pareja `moduloOrigen` + `folioReferencia` es idempotente y responde HTTP `200`.

## FAR-4 — Consultar una receta

Usa el folio devuelto por FAR-3:

```http
GET /api/recetas/FAR-REC-261211-B4C5D9FD
```

Respuesta observada:

```json
{
  "data": {
    "type": "receta",
    "attributes": {
      "folioReceta": "FAR-REC-261211-B4C5D9FD",
      "moduloOrigen": "CE",
      "folioReferencia": "DOC-CE-20261211-001",
      "pacienteUuid": "7f1c2a90-5b3e-4d21-9a8c-0e6f4b2d1a33",
      "estado": "LISTA_PARA_RECOGER",
      "entregasAutorizadas": 0,
      "entregasRealizadas": 0,
      "saldoPiezasRestante": 0,
      "vales": [],
      "fechaActualizacion": "2026-12-11T01:26:06"
    }
  }
}
```

## FAR-6 — Solicitar dosis unitaria

```http
POST /api/despachos-hospitalarios
Content-Type: application/json
```

```json
{
  "data": {
    "type": "despachoHospitalario",
    "attributes": {
      "moduloOrigen": "QX",
      "folioReferencia": "DOC-QX-20261211-001",
      "pacienteUuid": "7f1c2a90-5b3e-4d21-9a8c-0e6f4b2d1a33",
      "personalUuid": "afcfc87c-6389-4d72-8916-a13ec498d5b3",
      "tipoDespacho": "UNIDOSIS_SDU",
      "camaOSala": "PISO-2-CAMA-12",
      "prioridad": "NORMAL",
      "alergiasValidadasExpediente": true,
      "ventanaInicioUtc": "2026-12-11T00:00:00Z",
      "ventanaFinUtc": "2026-12-12T00:00:00Z",
      "versionOrdenes": "ORD-20261211-01",
      "partidas": [
        {
          "ordenUuid": "9a8bc987-4a10-4a90-8d1f-012345678901",
          "claveMedicamento": "010.000.0104.00",
          "dosis": "500 mg",
          "viaAdministracion": "ORAL",
          "frecuenciaHoras": 8,
          "cantidadSolicitada": 1
        }
      ]
    }
  }
}
```

El lote SDU debe abarcar exactamente 24 horas, incluir una versión del snapshot y referenciar cada orden activa
(`ordenUuid`).
Para aplicar cambios o suspensiones, Farmacia cancela el snapshot anterior sin despacharlo y libera sus reservas;
el módulo de piso reenvía después el snapshot vigente con una nueva versión.

Para kits (`tipoDespacho: KIT_QUIRURGICO`) hace falta identificar al anestesiólogo, en `anestesiologoUuid` o, como lo
manda Quirófano, en `personalUuid`; sin ninguno de los dos responde `400 DATOS_INVALIDOS`. `tipoIntervencion` es
opcional: si no llega, el kit se registra con intervención no especificada y la respuesta lo avisa en
`observacionesClinicas`. Los medicamentos controlados del kit quedan asignados al anestesiólogo. Una vez despachado,
el anestesiólogo registra el consumo real con `POST /api/despachos-hospitalarios/{folioDespacho}/conciliar-consumo`,
el folio de la hoja transoperatoria (`hojaConsumoReferencia`) y la cantidad consumida de cada narcótico; si lo
intenta otra persona responde `403 ANESTESIOLOGO_NO_ASIGNADO`.

La respuesta observada fue HTTP `201 Created`:

```json
{
  "data": {
    "type": "despachoHospitalario",
    "attributes": {
      "folioDespacho": "FAR-DSP-261211-1B5E6233",
      "estado": "PREPARANDO",
      "observacionesClinicas": []
    }
  }
}
```

Para consultar el estado, usa `GET /api/despachos-hospitalarios/{folioDespacho}`. La respuesta observada para el folio
de ejemplo fue:

```json
{
  "data": {
    "type": "despachoHospitalario",
    "attributes": {
      "folioDespacho": "FAR-DSP-261211-1B5E6233",
      "moduloOrigen": "QX",
      "folioReferencia": "DOC-QX-20261211-001",
      "tipoDespacho": "UNIDOSIS_SDU",
      "estado": "PREPARANDO",
      "fechaDespacho": "2026-12-11T01:26:06"
    }
  }
}
```

## Integraciones salientes

La API lee las URL y el modo de cada servicio desde `Modulos:<Modulo>:UrlBase` y
`Modulos:<Modulo>:Modo`. En modo `Http`, las llamadas a Seguridad, Trabajo Social, Expediente y Almacén usan los
clientes del servidor. El proveedor de Seguridad pide y reutiliza el token de servicio de `far-backend`; guarden
`CuentaServicio:ClientSecret` solo en el entorno local o en el almacén de secretos del despliegue.

Para preparar variables locales, copien `farmacia-integracion.env.example` a
`farmacia-integracion.env` y completen solo los secretos entregados por los equipos. Cárguenlo en una sesión de
PowerShell y levanten la API:

```powershell
Copy-Item .\farmacia-integracion.env.example .\farmacia-integracion.env
Get-Content .\farmacia-integracion.env | ForEach-Object {
    if ($_ -match '^\s*([^#=]+)=(.*)$') {
        [Environment]::SetEnvironmentVariable($matches[1].Trim(), $matches[2], 'Process')
    }
}
dotnet run --project src/Farmacia.Dispensacion.Api
```

El archivo local `farmacia-integracion.env` está excluido de Git. El ejemplo incluido en el repositorio no contiene
secretos. Seguridad y Almacén deben estar levantados y accesibles en las URL configuradas para ejecutar pruebas de
punta a punta; con URLs no disponibles, solo se verifica la respuesta de contingencia de Farmacia.

Cuando un módulo está en `Http`, el panel **Sistema › Estado de servicios** de la web lo revisa cada 30 segundos y
dice si contesta. Si el módulo tiene una ruta de salud propia, configúrala en `Modulos__<Modulo>__RutaSalud` (por
defecto se revisa `/`). Qué falta de cada módulo para conectarse de verdad está en el
[reporte de dependencias](dependencias.md).
