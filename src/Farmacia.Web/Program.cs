using Farmacia.Web.Configuracion;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Farmacia.Web.TiempoReal;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Puerto de la interfaz web de Farmacia. 0.0.0.0 permite entrar desde otras computadoras de la red local.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://0.0.0.0:5209");
}

builder.Services.Configure<OpcionesApi>(builder.Configuration.GetSection(OpcionesApi.Seccion));
builder.Services.Configure<OpcionesAutenticacion>(builder.Configuration.GetSection(OpcionesAutenticacion.Seccion));
builder.Services.Configure<OpcionesCatalogos>(builder.Configuration.GetSection(OpcionesCatalogos.Seccion));

builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<TokenSesionHandler>();

// Las vistas solo hablan con la API de Farmacia, y siempre desde el servidor (contrato del hospital, sección 5).
static void ConfigurarApi(IServiceProvider servicios, HttpClient cliente)
{
    var api = servicios.GetRequiredService<IOptions<OpcionesApi>>().Value;
    cliente.BaseAddress = new Uri(api.UrlBase.TrimEnd('/') + "/");
    cliente.Timeout = TimeSpan.FromSeconds(Math.Max(1, api.TiempoEsperaSegundos));
}

builder.Services.AddHttpClient<FarmaciaApiClient>(ConfigurarApi).AddHttpMessageHandler<TokenSesionHandler>();
builder.Services.AddHttpClient<AutenticacionService>(ConfigurarApi);
builder.Services.AddScoped<CatalogoService>();

// Panel de disponibilidad: la web revisa sus dos APIs y la interna le reporta las bases y los módulos.
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddHttpClient(EstadoServiciosService.ClienteSaludExterna, cliente => cliente.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddScoped<EstadoServiciosService>();

builder.Services.AddFarmaciaAuthentication(builder.Configuration, builder.Environment);

// Todas las páginas piden sesión, salvo las marcadas con [AllowAnonymous] (login y error).
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddRazorPages()
    .AddMvcOptions(opciones => opciones.Filters.Add<SesionExpiradaFilter>());

builder.Services.AddHealthChecks();

// Avisos en vivo: la Web escucha a la API y reenvía a los navegadores por su propio hub (WebSockets).
builder.Services.AddSignalR();
builder.Services.AddHostedService<RelevoEventosApi>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

// Las respuestas sin cuerpo (404 de una ruta inexistente o de una pantalla de otro rol) se muestran con la página de error.
app.UseStatusCodePagesWithReExecute("/Error", "?codigo={0}");

// Sin redirección a https, igual que la API (contrato del hospital, sección 5).
app.Use(async (contexto, siguiente) =>
{
    var encabezados = contexto.Response.Headers;
    encabezados.XContentTypeOptions = "nosniff";
    encabezados.XFrameOptions = "DENY";
    encabezados["Referrer-Policy"] = "same-origin";
    await siguiente();
});

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapHub<NotificacionesHub>(NotificacionesHub.Ruta);
app.MapHealthChecks("/salud").AllowAnonymous();

app.Run();

public partial class Program;
