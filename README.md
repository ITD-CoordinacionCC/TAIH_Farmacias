# TAIH_Farmacias

Servicio de Farmacias (`FAR`) de Hospitalin TAI: dispensación de recetas, distribución hospitalaria, validación
clínica, medicamentos controlados, farmacovigilancia e inventario con red fría. Equipo 5.

| Pieza | Proyecto | Puerto |
|-------|----------|--------|
| API REST (CQRS, .NET 10) | `src/Farmacia.Dispensacion.Api` | 5109 (asignado por el contrato del hospital) |
| Interfaz web (Razor Pages) | `src/Farmacia.Web` | 5209 |
| Base de datos (PostgreSQL) | [`Hospitalin.sql`](Hospitalin.sql) | 5432 |

## Documentación

- [Arquitectura](docs/arquitectura.md): capas, CQRS, base de datos, qué datos sirve y recibe el módulo, seguridad, logs y configuración.
- [Casos de uso](docs/casos-de-uso/README.md): los 31 CDU con su responsable, issue y estado.
- [Flujo de ramas](docs/flujo-de-ramas.md): ramas, pull requests, commits y workflows.
- Carga de trabajo de cada integrante en [docs/cargas](docs/cargas).

## Requisitos

- .NET SDK 10
- PostgreSQL 16 o superior (opcional; en modo Development la API usa una base en memoria)

## Cómo levantarlo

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

**Interfaz web** (con la API ya levantada):

```bash
dotnet run --project src/Farmacia.Web
# http://localhost:5209
```

En modo Development hay un usuario de prueba por rol, definido en `src/Farmacia.Web/appsettings.Development.json`.

**Integración con otros módulos:** cada módulo externo (Trabajo Social, Expediente, Almacén y Seguridad) se
configura en `Modulos:<Modulo>` con su `UrlBase` y su `Modo` (`Simulado` o `Http`). Ver la sección 9 de la
[arquitectura](docs/arquitectura.md#9-configuración-appsettings).

## Pruebas

```bash
dotnet test TAIH_Farmacias.sln
```

## Equipo

| Integrante | Rama |
|------------|------|
| @22041153ems | `feature/22041153ems` |
| @BolstAlex | `feature/bolstalex` |
| @AngelOrnelas16 | `feature/angelornelas16` |
