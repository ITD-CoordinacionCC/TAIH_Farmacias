# Auditoría técnica de requisitos del profesor

Fecha de revisión: 2026-12-15. Revisión del árbol de trabajo local; no se modificó `CONTRATO-HOSPITAL.md`.

## Resultado ejecutivo

La solución ya separa la interfaz, dos superficies de API y PostgreSQL primario/réplica en contenedores. Las APIs son dos instancias del mismo artefacto .NET con filtros de superficie distintos. La réplica es una copia física en hot standby con volumen separado, no una base de datos independiente. Web consume REST desde el servidor y retransmite eventos de la API interna mediante SignalR.

No se realizó una conversión de claves `bigint` a UUID: el cambio involucra todas las PK/FK, el modelo EF, handlers, seeds, pruebas y respuestas de administración. Los endpoints intermodulares no reciben esas claves, pero las operaciones internas sí usan IDs numéricos. La conversión requiere acordar estrategia de migración y compatibilidad antes de tocar datos/modelo.

## Hallazgos por requisito

| Requisito | Evidencia | Estado | Hallazgo / decisión |
|---|---|---|---|
| CQRS/MediatR | `src/Farmacia.Dispensacion.Api/Controllers`, `src/Farmacia.Dispensacion.Application/DependencyInjection.cs`, handlers de `Features/` | Cumple con excepciones de infraestructura | Los controladores de negocio envían comandos/consultas mediante `ISender`; los handlers usan `IWriteDbContext` para escritura y `IReadDbContext` para lectura. Auth, salud y middleware son endpoints técnicos, no casos de negocio. |
| Primario y réplica | `docker-compose.yml`, `db/docker/replica-entrypoint.sh`, `FarmaciaDbContexts.cs` | Cumple como primario/réplica; aclaración semántica | Volúmenes distintos, `pg_basebackup`, WAL y `hot_standby=on`; la réplica reportó streaming. Una réplica física comparte datos y no equivale a dos bases lógicas independientes. |
| Esquemas propios | `Hospitalin.sql` | Cumple | Los cuatro esquemas (`dispensacion`, `inventario`, `validacion_clinica`, `controlados`) son de Farmacia. Hay FK entre esos esquemas internos, pero el SQL no referencia esquemas/tablas de otros módulos. |
| Contenedores y superficies API | `docker-compose.yml`, `SuperficieApiMiddleware.cs`, `Program.cs` | Cumple con aclaración | Hay servicios separados para Web, API interna, API intermodular, primario y réplica. La lista permitida restringe la superficie intermodular. Ambas APIs comparten proyecto/imagen; la separación se hace por configuración y middleware. |
| Web sin acceso a datos | `Farmacia.Web.csproj`, `Farmacia.Web/Program.cs`, `FarmaciaApiClient.cs` | Cumple | Web referencia Domain y SignalR Client, no EF Core/Npgsql ni contextos. Las páginas llaman a la API por HTTP desde el servidor. |
| UI Razor y JS | `Pages/`, `wwwroot/js/`, `_Layout.cshtml`, `ejemplos-demo.js` | Cumple con observación | Razor genera páginas y formularios; JS mejora interacciones, completa ejemplos de demostración y muestra avisos. Los datos de negocio se obtienen mediante handlers de página/API. El script de ejemplos contiene catálogos de escenarios, pero filtra por rol antes de insertar los elementos de ejemplo al DOM. |
| Workers internos | `Api/BackgroundJobs/`, `Program.cs` | Cumple | `SemaforoCaducidadesWorker` y `RequerimientosWorker` heredan `BackgroundService`, crean scope y envían comandos vía `ISender`. Se registran en DI solo en la instancia interna por configuración de Compose. No hace falta duplicar un worker representativo. |
| SignalR después del commit | `PublicarBitacoraInterceptor.cs`, `NotificadorSignalR.cs` | Cumple para SaveChanges/transaction interceptada | Los eventos se acumulan dentro de una transacción y se publican al commit; rollback/fallo/cancelación los descarta. Fuera de una transacción explícita, se publican al terminar `SaveChanges`. El evento contiene tipo, origen/destino, referencia y fecha, no el cuerpo clínico. |
| Hub intermodular | `Api/Program.cs`, `SuperficieApiMiddleware.cs`, `Farmacia.Web/TiempoReal/RelevoEventosApi.cs` | Cumple la restricción | La instancia Intermodular no registra ni mapea `/hubs/eventos`; Web escucha la instancia interna y retransmite por `/hubs/notificaciones`. No se cambió el contrato. |
| UUID en todas las PK | `Hospitalin.sql`, `Domain/Entities/`, configuraciones EF | No cumple; requiere decisión | El modelo usa `long` y el SQL `bigint GENERATED ... AS IDENTITY` para las claves internas. Migrar requiere actualizar PK y FK en todos los esquemas, código, datos existentes y payloads de administración. Definir si el profesor exige UUID como PK física o si acepta UUID público más ID interno. |
| Dockerfiles publish | `src/Farmacia.Dispensacion.Api/Dockerfile`, `src/Farmacia.Web/Dockerfile`, `.github/workflows/` | Cumple | Ambos Dockerfiles son multi-etapa, publican Release y copian solo `/app` a la imagen ASP.NET runtime. Web no incluye fuente ni acceso a DB. CI compila las imágenes con Compose. |
| Clean Architecture / errores / pruebas | proyectos `Domain`, `Application`, `Infrastructure`, `Api`, `Web`; middleware global; `tests/` | Cumple según revisión y suite | Domain no referencia infraestructura; Application registra behaviors de validación y logging; las respuestas usan DTO/envelopes; hay manejo global de errores y pruebas unitarias/API/Web. |
| Visibilidad y autorización | `RolesWeb.cs`, `Navegacion/Menu.cs`, `_Layout.cshtml`, PageModels y atributos `[Authorize]` | Cumple por inspección y pruebas existentes | Menú e inicio se construyen con `Menu.Para(User)`, acciones de menor privilegio se condicionan, páginas y endpoints vuelven a validar en servidor. Las pruebas existentes comprueban respuestas 403 para operaciones no permitidas; los ejemplos demo también se filtran por rol antes de insertarse al DOM. |
| CDU-18 en dos páginas | `Navegacion/Menu.cs`, `CDU-18-control-condiciones.md` | Aclaración documental | Las opciones “Condiciones ambientales” y “Custodias y resguardos” son dos partes del mismo CDU-18, no dos implementaciones duplicadas. |
| Valores seguros de despliegue | `docker-compose.yml`, `appsettings*.json` | Adecuado solo para desarrollo | Compose por omisión usa Development, permite seed demo, tiene contraseñas fallback de desarrollo y configura el usuario PostgreSQL `postgres` para la API. Sobrescribir secretos/datos demo y crear un usuario de aplicación con privilegios mínimos antes de un despliegue real; no se alteró el acceso de DB sin plan para actualizar volúmenes ya inicializados. |

## Señales de tiempo real

1. Un handler agrega una fila a `inventario.bitacora_intermodular`.
2. `PublicarBitacoraInterceptor` toma las filas agregadas y espera el commit si hay transacción abierta.
3. `NotificadorSignalR` publica el evento en `/hubs/eventos` de la API interna.
4. `RelevoEventosApi` escucha el hub con token de servicio y vuelve a enviar el aviso a grupos de roles en `/hubs/notificaciones`.
5. El navegador con sesión autorizada recibe el aviso.

El evento no serializa el cuerpo clínico ni el tratamiento; sí incluye `ReferenciaId`, que según la operación puede ser un folio. Se debe confirmar con el hospital si esos folios se consideran datos sensibles y deben enmascararse. El transporte externo por SignalR queda deshabilitado deliberadamente.

## Autorización de interfaz y API

La Web tiene cuatro roles de personal: `FAR_AUXILIAR`, `FAR_FARMACEUTICO`, `FAR_RESPONSABLE_SANITARIO` y `FAR_SUPERVISOR`. `SERVICIO` es para llamadas de módulos, no para el menú de login.

El mapeo de pantallas se define en `src/Farmacia.Web/Seguridad/RolesWeb.cs` y `src/Farmacia.Web/Navegacion/Menu.cs`. Ventanilla y distribución se limitan principalmente a auxiliar/farmacéutico/supervisor; validación clínica y SRAM al farmacéutico/supervisor según la operación; libro y resguardos al responsable/supervisor para consulta, con registro/asignación más restringidos; operaciones de bloqueo, bajas y auditoría física al supervisor; recepción y gestión de requerimientos tienen políticas propias. Los PageModels y controladores vuelven a validar el rol, por lo que ocultar enlaces no es la única barrera.

Las pruebas actuales incluyen intentos directos y verifican 403 en operaciones protegidas. No se hizo una sesión visual manual con cada usuario de prueba ni se comprobaron todos los enlaces desde un navegador; esa prueba sigue recomendada para confirmar el DOM final de cada perfil.

## Procesos en segundo plano

- `SemaforoCaducidadesWorker`: espera inicial configurable y ejecuta periódicamente `GenerarReporteCaducidadesCommand`.
- `RequerimientosWorker`: consolida stock crítico, vales pendientes y datos faltantes con `ConsolidarRequerimientosCommand`.
- `RelevoEventosApi` en Web: proceso hospedado que mantiene conexiones SignalR a la API y reintenta ante desconexiones.

Los workers corren dentro de contenedores API/Web y son equivalentes funcionalmente a WebJobs para este despliegue; no se usa el servicio Azure WebJobs.

## Aclaraciones pendientes del profesor/equipo

1. ¿“Dos bases independientes” quiere decir dos motores/volúmenes aislados con replicación (lo implementado), o dos bases lógicas separadas? Dos bases lógicas independientes no pueden ser, a la vez, una réplica física de lectura del mismo primario.
2. ¿Todas las PK físicas deben ser UUID, incluyendo tablas internas y subfilas, o basta con UUID como identificador externo? Si se exige PK UUID, planear migración de todas las PK/FK y datos; no es una edición segura para aplicar sobre una base con datos sin migración aprobada.
3. ¿Se requiere un proyecto/binario distinto para cada API, o se acepta el mismo artefacto con superficies aisladas por contenedor? La implementación actual es esta última.
4. ¿Se exige una prueba de carga cuantificada (p. ej. 80,000 conexiones) y Redis? El sistema actual usa caché en memoria y no contiene Redis.
5. Para integraciones reales, se necesitan endpoints/credenciales de Almacén, Expediente, Trabajo Social y Seguridad. Los modos simulados no demuestran interoperabilidad real.
6. ¿Cuál es el mecanismo de gestión de secretos del despliegue? Los valores por defecto de Compose son solo para desarrollo y no deben promoverse a un entorno real.
7. ¿Se puede crear y migrar un usuario PostgreSQL exclusivo de la aplicación con permisos CRUD mínimos, dejando `postgres` solo para inicialización/administración? La configuración actual conecta la API con el superusuario.

## Comandos de verificación

Los resultados de ejecución deben registrarse en el informe de la revisión o CI correspondiente; este documento no sustituye la salida real de `dotnet build`, `dotnet test`, `node --check` ni Docker Compose.
