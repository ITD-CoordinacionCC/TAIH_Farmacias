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

## Configuración

| Clave | Para qué |
|-------|----------|
| `Api:UrlBase` | URL de la API de Farmacia |
| `Api:ClientId` / `Api:ClientSecret` | Cuenta con la que la Web pide los tokens a `POST /api/auth/token` |
| `Autenticacion:Usuarios` | Cuentas que pueden entrar: usuario, nombre, rol, `personalUuid` y `ContrasenaHash` |
| `Catalogos:Almacenes` | Nombres de los almacenes de Farmacia |

Las contraseñas se guardan con PBKDF2 (`PBKDF2$iteraciones$sal$hash`). Para generar un hash nuevo se usa
`HashContrasena.Generar("contraseña")`. Fuera de Development, los usuarios y el `ClientSecret` se configuran con
variables de entorno (por ejemplo `Api__ClientSecret`). Cuando Seguridad Informática publique su API, el inicio de
sesión se mueve a `AutenticacionService.PedirTokenAsync`.

## Cómo está organizada

| Carpeta | Qué tiene |
|---------|-----------|
| `Pages/<Área>/` | Una página por caso de uso (`.cshtml` y su `PageModel`) |
| `Paginas/PaginaFarmacia.cs` | Base de las páginas: usuario, mensajes y validación; filtro que manda al login si el token vence |
| `Servicios/FarmaciaApiClient.cs` | Llamadas a la API: envuelve `{ data: { type, attributes } }` y traduce `errors[]` a mensajes |
| `Servicios/CatalogoService.cs` | Catálogo de medicamentos (FAR-1), lotes y almacenes para los formularios |
| `Modelos/ModelosApi.cs` | Respuestas de la API que muestra la interfaz |
| `Seguridad/` | Inicio de sesión, hash de contraseñas y roles de cada pantalla (`RolesWeb`) |
| `Navegacion/Menu.cs` | Menú y tarjetas de inicio por rol |

## Agregar la pantalla de un caso de uso

1. Agrega los roles de la pantalla en `Seguridad/RolesWeb.cs`, con los mismos que pide el controlador de la API.
2. Agrega el modelo de la respuesta en `Modelos/ModelosApi.cs`, solo con los campos que vas a mostrar.
3. Crea `Pages/<Área>/<Pantalla>.cshtml(.cs)`:
   - el `PageModel` hereda de `PaginaFarmacia` y lleva `[Authorize(Roles = RolesWeb.TuPantalla)]`;
   - usa `FarmaciaApiClient` (`GetAsync`, `PostAsync`, `PutAsync`) y `Correcto(resultado)` para mostrar los errores de la API;
   - tras guardar algo, pon el mensaje en `Exito` y redirige a la consulta por folio.
4. Agrega la opción en `Navegacion/Menu.cs`.
5. Agrega sus pruebas en `tests/Farmacia.Web.Tests` con `FabricaWeb` y `ApiFalsa`.

Las pantallas de `ValidacionClinica/Prescripcion` y `Inventario/BajasTecnicas` son buenos ejemplos para empezar.
