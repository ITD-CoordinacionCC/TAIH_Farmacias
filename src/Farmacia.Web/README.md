# Farmacia.Web

Interfaz web del Servicio de Farmacias (Razor Pages, .NET 10, puerto 5209).

El navegador solo habla con esta aplicación. Es el **servidor** de la Web el que llama a `Farmacia.Dispensacion.Api`
(contrato del hospital, sección 5: las vistas solo llaman a la API de su propio módulo, desde el servidor).

## Cómo levantarla

```bash
dotnet run --project src/Farmacia.Dispensacion.Api   # API en http://localhost:5109
dotnet run --project src/Farmacia.Web                # Web en http://localhost:5209
```

En modo Development hay un usuario de prueba por rol (`appsettings.Development.json`). La contraseña de todos es
`Farmacia2026!`:

| Usuario | Rol |
|---------|-----|
| `auxiliar` | `FAR_AUXILIAR` |
| `farmaceutico` | `FAR_FARMACEUTICO` |
| `responsable` | `FAR_RESPONSABLE_SANITARIO` |
| `supervisor` | `FAR_SUPERVISOR` |

## Pantallas por rol

El menú y las tarjetas de inicio solo muestran las pantallas del rol de quien entra (`Navegacion/Menu.cs`), y cada
página repite la restricción con los roles de `Seguridad/RolesWeb.cs`. Aux = `auxiliar`, Farm = `farmaceutico`,
Resp = `responsable`, Sup = `supervisor`.

| Sección | Pantalla | CDU | Aux | Farm | Resp | Sup |
|---------|----------|-----|:---:|:----:|:----:|:---:|
| Dispensación | Vigencia de derechos | 01 | ✓ | ✓ | | ✓ |
| Dispensación | Recetas y ventanilla | 02, 04 | ✓ | ✓ | | ✓ |
| Dispensación | Recetas resurtibles | 03 | ✓ | ✓ | | ✓ |
| Dispensación | Vales por desabasto | 05, 06 | ✓ | ✓ | | ✓ |
| Distribución | Urgencias (Carro rojo) | 07 | ✓ | ✓ | | ✓ |
| Distribución | SDU y kits quirúrgicos | 08 | ✓ | ✓ | | ✓ |
| Distribución | Devoluciones | 09 | ✓ | ✓ | ✓ | ✓ |
| Distribución | Medios de contraste y hemoderivados | 27 | ✓ | ✓ | | ✓ |
| Validación clínica | Interacciones y duplicidades | 10 | ✓ | ✓ | ✓ | ✓ |
| Validación clínica | Validar prescripción | 11 | | ✓ | | ✓ |
| Validación clínica | Ajuste posológico | 12 | | ✓ | | ✓ |
| Validación clínica | Alternativas terapéuticas | 25 | | ✓ | ✓ | |
| Validación clínica | Reglas clínicas | 30 | | ✓ | ✓ | ✓ |
| Medicamentos controlados | Libro de narcóticos | 13 | | | ✓ | ✓ |
| Medicamentos controlados | Custodias y resguardos | 18 | | | ✓ | ✓ |
| Farmacovigilancia | Reacciones adversas (SRAM) | 14 | | ✓ | | |
| Inventario | Catálogo y existencias | 16 | ✓ | ✓ | ✓ | ✓ |
| Inventario | Administrar catálogo | 28 | | ✓ | ✓ | |
| Inventario | Semáforo de caducidades | 19 | ✓ | ✓ | | ✓ |
| Inventario | Bloqueo de lotes | 15 | | | | ✓ |
| Inventario | Cadena de frío | 17 | ✓ | ✓ | | ✓ |
| Inventario | Condiciones ambientales | 18 | ✓ | ✓ | ✓ | ✓ |
| Inventario | Bajas técnicas | 20 | | | | ✓ |
| Inventario | Auditoría física | 29 | | | | ✓ |
| Inventario | Traspasos y carros rojos | 31 | ✓ | ✓ | | ✓ |
| Abasto | Requerimientos | 21, 23, 24 | ✓ | ✓ | ✓ | ✓ |
| Abasto | Bitácora de envíos | 22 | ✓ | ✓ | | ✓ |
| Abasto | Recepción de lotes | 26 | ✓ | | | ✓ |

Dentro de algunas pantallas, ciertas acciones son de un solo rol: decidir un ajuste posológico, configurar
alternativas y editar reglas clínicas son del farmacéutico; registrar asientos en el libro y asignar custodias, del
responsable sanitario; cambiar el estado de un requerimiento y enviarlo a Almacén, del auxiliar y el supervisor. Los
demás roles con acceso solo consultan.

## Configuración

| Clave | Para qué |
|-------|----------|
| `Api:UrlBase` | URL de la API de Farmacia |
| `Api:ClientId` / `Api:ClientSecret` | Cuenta con la que la Web pide los tokens a `POST /api/auth/token` |
| `Api:TiempoReal` | Avisos en vivo: la Web escucha `/hubs/eventos` de la API y los reenvía al navegador (`true` por defecto) |
| `Autenticacion:Usuarios` | Cuentas que pueden entrar: usuario, nombre, rol, `personalUuid` y `ContrasenaHash` |
| `Catalogos:Almacenes` | Nombres de los almacenes de Farmacia |
| `Seguridad:Sso:Habilitado` | Activa el acceso OIDC con Seguridad Informática; apagado por defecto |
| `Seguridad:Sso:Authority`, `ClientId`, `ClientSecret` | URL y credenciales de la aplicación web confidencial registrada en Seguridad |

Las contraseñas se guardan con PBKDF2 (`PBKDF2$iteraciones$sal$hash`). Para generar un hash nuevo se usa
`HashContrasena.Generar("contraseña")`. Fuera de Development, los usuarios y el `ClientSecret` se configuran con
variables de entorno (por ejemplo `Api__ClientSecret`). Si `Api:ClientSecret` va vacío, la API responde 401 y nadie
puede entrar.

Por defecto, el inicio de sesión usa las cuentas locales de Development para no interrumpir la demo. Para habilitar
OIDC cambia `Seguridad:Sso:Habilitado=true` y configura `Seguridad:Sso:Authority`, `ClientId` y `ClientSecret`
con los valores entregados por Seguridad Informática. Registra exactamente `http://<ip-de-farmacia>:5209/signin-oidc`
y `http://<ip-de-farmacia>:5209/signout-callback-oidc` como URIs de retorno. Usa una aplicación CONFIDENCIAL:
la Web valida el token RS256 y los roles FAR del módulo, conserva los tokens en el servidor y entrega al navegador solo
una cookie de sesión protegida. Al activar OIDC se deshabilita el login local.

## Cómo está organizada

| Carpeta | Qué tiene |
|---------|-----------|
| `Pages/<Área>/` | Una página por caso de uso (`.cshtml` y su `PageModel`) |
| `Paginas/PaginaFarmacia.cs` | Base de las páginas: usuario, mensajes y validación; filtro que manda al login si el token vence |
| `Servicios/FarmaciaApiClient.cs` | Llamadas a la API: envuelve `{ data: { type, attributes } }` y traduce `errors[]` a mensajes |
| `Servicios/CatalogoService.cs` | Catálogo de medicamentos (FAR-1), lotes y almacenes para los formularios |
| `Modelos/` | Respuestas de la API que muestra la interfaz: `ModelosApiDispensacion.cs` (derechos, recetas, resurtibles, vales, urgencias, despachos hospitalarios, devoluciones e interacciones), `ModelosApiAdministracion.cs` (existencias, administración del catálogo, reglas clínicas, alternativas, envíos, seguimiento de resurtido, auditorías, traspasos y despachos especializados) y `ModelosApi.cs` (prescripción, ajuste posológico, libro de narcóticos, SRAM, lotes, frío y condiciones, custodias, bajas, requerimientos y recepción) |
| `Seguridad/` | Inicio de sesión, hash de contraseñas y roles de cada pantalla (`RolesWeb`) |
| `Navegacion/Menu.cs` | Menú y tarjetas de inicio por rol |
| `TiempoReal/` | Avisos en vivo (SignalR): relevo desde la API, hub del navegador y a qué roles va cada tipo de evento |
| `wwwroot/js/notificaciones.js` | Muestra los avisos como toast, con **Ver** u **Actualizar** si es la pantalla abierta |

## Agregar una pantalla

1. Define sus roles en `Seguridad/RolesWeb.cs`, iguales a los del controlador de la API.
2. Agrega el modelo de la respuesta en el archivo de `Modelos/` que le corresponda y crea `Pages/<Área>/<Pantalla>.cshtml(.cs)`, con un
   `PageModel` que herede de `PaginaFarmacia` y use `FarmaciaApiClient`.
3. Agrega la opción en `Navegacion/Menu.cs` y sus pruebas en `tests/Farmacia.Web.Tests` (`FabricaWeb` y `ApiFalsa`).

`ValidacionClinica/Prescripcion` e `Inventario/BajasTecnicas` sirven de ejemplo.
