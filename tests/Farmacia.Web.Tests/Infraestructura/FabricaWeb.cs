using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace Farmacia.Web.Tests.Infraestructura;

/// <summary>Levanta la interfaz web en memoria, conectada a una <see cref="ApiFalsa"/> en lugar de la API real.</summary>
public sealed partial class FabricaWeb : WebApplicationFactory<Program>
{
    public const string Contrasena = "Farmacia2026!";

    public ApiFalsa Api { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development carga los usuarios de prueba de appsettings.Development.json.
        builder.UseEnvironment("Development");
        // El relevo en tiempo real abre su propia conexión a la API; aquí no hay API real y ensuciaría las peticiones.
        builder.UseSetting("Api:TiempoReal", "false");
        builder.ConfigureTestServices(servicios =>
        {
            // No depender del llavero DPAPI del perfil Windows que ejecuta las pruebas.
            var carpetaLlaves = Path.Combine(Path.GetTempPath(), "Hospitalin", "Farmacia.Web.Tests", Guid.NewGuid().ToString("N"));
            servicios.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(carpetaLlaves));
            servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                opciones.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = Api));
        });
    }

    public HttpClient NuevoCliente() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    /// <summary>Inicia sesión con un usuario de prueba y regresa la respuesta del POST al login.</summary>
    public static async Task<HttpResponseMessage> IniciarSesionAsync(HttpClient cliente, string usuario, string contrasena = Contrasena)
    {
        var token = await TokenAntifalsificacionAsync(cliente, "/Login");
        return await cliente.PostAsync("/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Usuario"] = usuario,
            ["Contrasena"] = contrasena,
            ["__RequestVerificationToken"] = token
        }));
    }

    /// <summary>Envía un formulario de una página con su token antifalsificación.</summary>
    public static async Task<HttpResponseMessage> EnviarFormularioAsync(HttpClient cliente, string pagina, string? handler, Dictionary<string, string> campos)
    {
        campos["__RequestVerificationToken"] = await TokenAntifalsificacionAsync(cliente, pagina);
        var url = handler is null ? pagina : $"{pagina}{(pagina.Contains('?') ? '&' : '?')}handler={handler}";
        return await cliente.PostAsync(url, new FormUrlEncodedContent(campos));
    }

    public static async Task<string> TokenAntifalsificacionAsync(HttpClient cliente, string pagina)
    {
        var respuesta = await cliente.GetAsync(pagina);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = await respuesta.Content.ReadAsStringAsync();
        return TokenRegex().Match(html).Groups[1].Value;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenRegex();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Api.Dispose();
        }
    }
}
