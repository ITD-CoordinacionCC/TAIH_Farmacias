using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Farmacia.Dispensacion.Api.Salud;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>Panel de disponibilidad: GET /api/estado-servicios y la revisión de bases y módulos.</summary>
public sealed class EstadoServiciosTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

    [Fact]
    public async Task ReportaCadaBaseYModulo_ConElEstadoQueCorresponde()
    {
        var modulos = new ModulosFalsos();
        await using var factory = CrearFactory("Interna", modulos);
        var client = await ClienteConRolAsync(factory, RolesFarmacia.Farmaceutico);

        var respuesta = await client.GetAsync("/api/estado-servicios?actualizar=true");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var servicios = await LeerServiciosAsync(respuesta);
        Assert.Equal(
            ["bd-transaccional", "bd-replica", "seguridad", "almacen", "expediente", "trabajo-social"],
            servicios.Keys.ToArray());

        Assert.Equal(EstadoServicio.Disponible, servicios["bd-transaccional"].GetProperty("estado").GetString());
        Assert.Equal(EstadoServicio.Disponible, servicios["bd-replica"].GetProperty("estado").GetString());
        Assert.Equal(TipoServicio.Propio, servicios["bd-replica"].GetProperty("tipo").GetString());

        // Seguridad en modo Simulado: no se le llama.
        Assert.Equal(EstadoServicio.Simulado, servicios["seguridad"].GetProperty("estado").GetString());
        Assert.DoesNotContain(modulos.Peticiones, p => p.Host == "seguridad.prueba");

        // Almacén contesta 404 en su ruta de salud: está arriba.
        Assert.Equal(EstadoServicio.Disponible, servicios["almacen"].GetProperty("estado").GetString());
        Assert.Contains(modulos.Peticiones, p => p.Host == "almacen.prueba" && p.AbsolutePath == "/salud");

        // Expediente no contesta a tiempo y Trabajo Social rechaza la conexión.
        Assert.Equal(EstadoServicio.SinRespuesta, servicios["expediente"].GetProperty("estado").GetString());
        Assert.Contains("No respondió", servicios["expediente"].GetProperty("detalle").GetString());
        Assert.Equal(EstadoServicio.SinRespuesta, servicios["trabajo-social"].GetProperty("estado").GetString());
        Assert.Equal(TipoServicio.Externo, servicios["trabajo-social"].GetProperty("tipo").GetString());

        // El panel no revela direcciones.
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain(".prueba", cuerpo);
    }

    [Fact]
    public async Task NoExisteEnLaApiExterna()
    {
        await using var factory = CrearFactory("Intermodular", new ModulosFalsos());
        var client = await ClienteConRolAsync(factory, RolesFarmacia.Servicio);

        var respuesta = await client.GetAsync("/api/estado-servicios");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task EsSoloParaElPersonalDeFarmacia()
    {
        await using var factory = CrearFactory("Interna", new ModulosFalsos());
        var anonimo = factory.CreateClient();
        var servicio = await ClienteConRolAsync(factory, RolesFarmacia.Servicio);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync("/api/estado-servicios")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await servicio.GetAsync("/api/estado-servicios")).StatusCode);
    }

    private static WebApplicationFactory<Program> CrearFactory(string superficie, ModulosFalsos modulos) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Api:Superficie"] = superficie,
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"EstadoServicios_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false",
                    ["EstadoServicios:RevisionAutomatica"] = "false",
                    ["Modulos:Seguridad:Modo"] = "Simulado",
                    ["Modulos:Seguridad:UrlBase"] = "http://seguridad.prueba",
                    ["Modulos:Almacen:Modo"] = "Http",
                    ["Modulos:Almacen:UrlBase"] = "http://almacen.prueba",
                    ["Modulos:Almacen:RutaSalud"] = "/salud",
                    ["Modulos:Expediente:Modo"] = "Http",
                    ["Modulos:Expediente:UrlBase"] = "http://expediente.prueba",
                    ["Modulos:TrabajoSocial:Modo"] = "Http",
                    ["Modulos:TrabajoSocial:UrlBase"] = "http://trabajo-social.prueba"
                });
            });
            builder.ConfigureTestServices(servicios =>
                servicios.Configure<HttpClientFactoryOptions>(MonitorServicios.ClienteHttp,
                    opciones => opciones.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = modulos)));
        });

    private static async Task<HttpClient> ClienteConRolAsync(WebApplicationFactory<Program> factory, string rol)
    {
        var client = factory.CreateClient();
        var resp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "secreto-demo",
            ["rol"] = rol
        }));
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        var token = doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<Dictionary<string, JsonElement>> LeerServiciosAsync(HttpResponseMessage respuesta)
    {
        using var doc = await JsonDocument.ParseAsync(await respuesta.Content.ReadAsStreamAsync());
        Assert.Equal("estadoServicios", doc.RootElement.GetProperty("data").GetProperty("type").GetString());
        return doc.RootElement.GetProperty("data").GetProperty("attributes").EnumerateArray()
            .ToDictionary(s => s.GetProperty("clave").GetString()!, s => s.Clone());
    }

    /// <summary>Simula los módulos: Almacén contesta 404, Expediente no contesta y Trabajo Social rechaza la conexión.</summary>
    private sealed class ModulosFalsos : HttpMessageHandler
    {
        public ConcurrentQueue<Uri> Peticiones { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Peticiones.Enqueue(request.RequestUri!);
            switch (request.RequestUri!.Host)
            {
                case "almacen.prueba":
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                case "expediente.prueba":
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    return new HttpResponseMessage(HttpStatusCode.OK);
                default:
                    throw new HttpRequestException("Conexión rechazada");
            }
        }
    }
}
