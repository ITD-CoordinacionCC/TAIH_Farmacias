using System.Text.Json;
using Farmacia.Dispensacion.Api.BackgroundJobs;
using Farmacia.Dispensacion.Api.Middleware;
using Farmacia.Dispensacion.Api.Security;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Puerto oficial asignado a Servicio de Farmacias en CONTRATO-HOSPITAL.md (Sección 5)
// 0.0.0.0 permite conexiones entrantes desde otras laptops en la red LAN durante integración.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://0.0.0.0:5109");
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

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
builder.Services.AddSwaggerGen();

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

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Regla Sección 5 CONTRATO-HOSPITAL.md: ningún módulo redirige a HTTPS.
app.UseCors("FrontendLocal");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Sembrado automático en modo InMemory para pruebas locales sin Postgres.
// SembrarDatosDemo=true permite sembrar el mismo catálogo de demostración en una base PostgreSQL vacía.
if (app.Configuration.GetValue<bool>("UseInMemoryDatabase") || app.Configuration.GetValue<bool>("SembrarDatosDemo"))
{
    using var scope = app.Services.CreateScope();
    var writeDb = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
    await DatabaseSeeder.SeedAsync(writeDb);
}

app.Run();

public partial class Program;
