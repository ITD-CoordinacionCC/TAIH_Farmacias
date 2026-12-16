using System.Text.Json;
using Farmacia.Dispensacion.Api.BackgroundJobs;
using Farmacia.Dispensacion.Api.Hubs;
using Farmacia.Dispensacion.Api.Middleware;
using Farmacia.Dispensacion.Api.Salud;
using Farmacia.Dispensacion.Api.Security;
using Farmacia.Dispensacion.Api.Swagger;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// Puerto oficial asignado a Servicio de Farmacias en CONTRATO-HOSPITAL.md (Sección 5)
// 0.0.0.0 permite conexiones entrantes desde otras laptops en la red LAN durante integración.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://0.0.0.0:5109");
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var esSuperficieIntermodular = string.Equals(builder.Configuration["Api:Superficie"], "Intermodular", StringComparison.OrdinalIgnoreCase);

// Tiempo real: solo la superficie Interna publica el hub /hubs/eventos (CONTRATO-HOSPITAL.md prohíbe avisos push entre módulos).
if (!esSuperficieIntermodular)
{
    builder.Services.AddSignalR();
    builder.Services.Replace(ServiceDescriptor.Singleton<INotificadorEventos, NotificadorSignalR>());
}

builder.Services.AddHealthChecks()
    .AddCheck<SaludBaseDatos>("base-de-datos");

// Disponibilidad de las bases y de los módulos de los que depende Farmacia (GET /api/estado-servicios, solo en la interna).
builder.Services.AddHttpClient(MonitorServicios.ClienteHttp, client => client.Timeout = MonitorServicios.TiempoEspera);
builder.Services.AddSingleton<MonitorServicios>();
if (!esSuperficieIntermodular && builder.Configuration.GetValue("EstadoServicios:RevisionAutomatica", true))
{
    builder.Services.AddHostedService<MonitorServiciosWorker>();
}

// CDU-19: clasificación automática y periódica del semáforo de caducidades.
if (builder.Configuration.GetValue("Caducidades:EvaluacionAutomatica", true))
{
    builder.Services.AddHostedService<SemaforoCaducidadesWorker>();
}

// CDU-21: consolidación automática de lo que Farmacia debe pedir a Almacén y a los módulos clínicos.
if (builder.Configuration.GetValue("Requerimientos:ConsolidacionAutomatica", true))
{
    builder.Services.AddHostedService<RequerimientosWorker>();
}

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddControllers()
    .AddJsonOptions(opt =>
    {
        opt.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    })
    .ConfigureApiBehaviorOptions(opciones =>
    {
        // Sección 3 del contrato: los errores que ASP.NET genera antes del controlador también van en errors[].
        opciones.InvalidModelStateResponseFactory = ErroresContrato.ModeloInvalido;
        // Sin ProblemDetails automáticos; UseStatusCodePages escribe el cuerpo del contrato (404, 405, 415).
        opciones.SuppressMapClientErrors = true;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RegistroFoliosDemo>();
builder.Services.AddSingleton<EjemplosSwagger>();
builder.Services.AddSwaggerGen(opciones =>
{
    opciones.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "API de Farmacia (FAR)",
        Version = "v1",
        Description = DocumentacionSwagger.Descripcion
    });
    opciones.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Pega solo el accessToken que regresa POST /api/auth/token, sin la palabra Bearer."
    });
    opciones.AddSecurityRequirement(documento => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", documento)] = []
    });
    opciones.OperationFilter<EjemplosOperationFilter>();
    if (string.Equals(builder.Configuration["Api:Superficie"], "Intermodular", StringComparison.OrdinalIgnoreCase))
    {
        opciones.DocInclusionPredicate((_, descripcion) =>
        {
            var ruta = "/" + (descripcion.RelativePath ?? string.Empty).Split('?')[0];
            return SuperficieApiMiddleware.EsRutaPublica(descripcion.HttpMethod ?? string.Empty, ruta);
        });
    }
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendLocal", policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

builder.Services.AddAutenticacionHospital();
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages(ErroresContrato.SinCuerpoAsync);
// Debe ejecutarse antes de Swagger y de la autorización para que la instancia intermodular
// tampoco revele las rutas internas en la documentación.
app.UseMiddleware<SuperficieApiMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(ui =>
    {
        ui.DocumentTitle = "Farmacia · Swagger";
        ui.EnablePersistAuthorization();
        ui.EnableTryItOutByDefault();
        ui.DisplayRequestDuration();
        ui.DefaultModelsExpandDepth(-1);
    });

    // Recuerda los folios que regresa la API para proponerlos en Swagger y en la web.
    app.UseMiddleware<RegistroFoliosMiddleware>();
    app.MapGet("/api/demo/ultimos-folios", (RegistroFoliosDemo registro) => Results.Ok(new
        {
            data = new
            {
                type = "ultimosFolios",
                attributes = registro.Valores.ToDictionary(v => v.Key, v => v.Value)
            }
        }))
        .RequireAuthorization()
        .ExcludeFromDescription();
}

// Regla Sección 5 CONTRATO-HOSPITAL.md: ningún módulo redirige a HTTPS.
app.UseCors("FrontendLocal");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
if (!esSuperficieIntermodular)
{
    app.MapHub<EventosHub>(EventosHub.Ruta);
}
app.MapHealthChecks("/salud").AllowAnonymous();

// Sembrado automático en modo InMemory para pruebas locales sin Postgres.
// SembrarDatosDemo=true permite sembrar el mismo catálogo de demostración en una base PostgreSQL vacía.
if (app.Configuration.GetValue<bool>("UseInMemoryDatabase") || app.Configuration.GetValue<bool>("SembrarDatosDemo"))
{
    using var scope = app.Services.CreateScope();
    var writeDb = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
    await DatabaseSeeder.SeedAsync(writeDb);
    await DatabaseSeeder.SembrarEscenarioDemoAsync(writeDb);
}

app.Run();

public partial class Program;
