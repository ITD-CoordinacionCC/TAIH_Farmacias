using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Api.BackgroundJobs;
using Farmacia.Dispensacion.Api.Middleware;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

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
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendLocal", policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptsAccessor) =>
    {
        var jwt = jwtOptsAccessor.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Emisor,
            ValidateAudience = true,
            ValidAudience = jwt.Audiencia,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.ObtenerLlaveEfectiva())),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            RoleClaimType = "rol",
            NameClaimType = "sub"
        };

        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                var err = new ContratoErrorResponse([
                    new ContratoErrorItem("NO_AUTENTICADO", "Unauthorized",
                        "Token JWT ausente, expirado o inválido.", StatusCodes.Status401Unauthorized)
                ]);
                await context.Response.WriteAsync(JsonSerializer.Serialize(err, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                var err = new ContratoErrorResponse([
                    new ContratoErrorItem("ROL_SIN_PERMISO", "Forbidden",
                        "El rol del token no tiene autorización para este recurso.", StatusCodes.Status403Forbidden)
                ]);
                await context.Response.WriteAsync(JsonSerializer.Serialize(err, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            }
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseExceptionHandler();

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
