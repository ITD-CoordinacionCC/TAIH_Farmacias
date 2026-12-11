using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>Los errores previos al controlador también usan la lista errors[] del contrato.</summary>
public sealed class FormatoErroresContratoTests
{
    private static WebApplicationFactory<Program> CrearFactory(string dbName) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = dbName,
                    ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado"
                });
            });
        });

    private static async Task<HttpClient> ClienteConRolAsync(WebApplicationFactory<Program> factory, string rol)
    {
        var client = factory.CreateClient();
        var tokenResp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "pruebas", ["client_secret"] = "secreto", ["rol"] = rol
        }));
        using var doc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Revisa que la respuesta tenga el formato del contrato y regresa los errores.</summary>
    private static async Task<JsonElement[]> ErroresDelContratoAsync(HttpResponseMessage resp, HttpStatusCode esperado, string codigo)
    {
        Assert.Equal(esperado, resp.StatusCode);
        var json = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement;
        var errores = json.GetProperty("errors");
        Assert.Equal(JsonValueKind.Array, errores.ValueKind);
        var lista = errores.EnumerateArray().ToArray();
        Assert.NotEmpty(lista);
        Assert.All(lista, e =>
        {
            Assert.Equal(codigo, e.GetProperty("code").GetString());
            Assert.Equal((int)esperado, e.GetProperty("status").GetInt32());
            var detalle = e.GetProperty("detail").GetString();
            Assert.False(string.IsNullOrWhiteSpace(detalle));
            Assert.DoesNotContain("Farmacia.Dispensacion", detalle);   // no filtra nombres de clases
            Assert.DoesNotContain("could not be converted", detalle);  // no deja mensajes en inglés
        });
        return lista;
    }

    private static StringContent Json(string cuerpo, string tipo = "application/json") =>
        new(cuerpo, Encoding.UTF8, tipo);

    private static void AlgunDetalleContiene(JsonElement[] errores, params string[] textos) =>
        Assert.Contains(errores, e => textos.All(t => e.GetProperty("detail").GetString()!.Contains(t)));

    [Fact]
    public async Task JsonMalFormado_EnRecetas_Responde400ConLista()
    {
        await using var factory = CrearFactory($"ErrJson_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "SERVICIO");

        var resp = await client.PostAsync("/api/recetas", Json("""{"data":{"""));

        await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
    }

    [Fact]
    public async Task FechaInvalida_DiceQueCampoFalla()
    {
        await using var factory = CrearFactory($"ErrFecha_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "SERVICIO");

        var resp = await client.PostAsync("/api/recetas",
            Json("""{"data":{"type":"receta","attributes":{"fechaEmision":"ayer"}}}"""));

        var errores = await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
        AlgunDetalleContiene(errores, "data.attributes.fechaEmision");
    }

    [Fact]
    public async Task SinCuerpo_UnSoloError()
    {
        await using var factory = CrearFactory($"ErrVacio_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "SERVICIO");

        var resp = await client.PostAsync("/api/recetas", Json(""));

        var errores = await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
        var error = Assert.Single(errores);
        Assert.Contains("Falta el cuerpo", error.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ObjetoVacio_PideData()
    {
        await using var factory = CrearFactory($"ErrData_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "SERVICIO");

        var resp = await client.PostAsync("/api/recetas", Json("{}"));

        var errores = await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
        AlgunDetalleContiene(errores, "'data'");
    }

    [Fact]
    public async Task ParametroObligatorioFaltante()
    {
        await using var factory = CrearFactory($"ErrParam_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "FAR_FARMACEUTICO");

        var resp = await client.GetAsync("/api/alternativas-terapeuticas");

        var errores = await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
        AlgunDetalleContiene(errores, "claveOrigen");
    }

    [Fact]
    public async Task ParametroConValorInvalido()
    {
        await using var factory = CrearFactory($"ErrValor_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var resp = await client.GetAsync("/api/cadena-frio/lecturas?desde=ayer");

        var errores = await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
        AlgunDetalleContiene(errores, "desde", "ayer");
    }

    [Fact]
    public async Task LectorManual_JsonMalFormado_Responde400()
    {
        await using var factory = CrearFactory($"ErrLector_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var resp = await client.PostAsync("/api/traspasos-internos", Json("""{"data":{"""));

        await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
    }

    [Fact]
    public async Task LectorManual_TipoEquivocado_DiceQueCampo()
    {
        await using var factory = CrearFactory($"ErrTipo_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var resp = await client.PostAsync("/api/traspasos-internos",
            Json("""{"data":{"type":"transferencia","attributes":{"cantidad":"diez"}}}"""));

        var errores = await ErroresDelContratoAsync(resp, HttpStatusCode.BadRequest, "DATOS_INVALIDOS");
        AlgunDetalleContiene(errores, "cantidad");
    }

    [Fact]
    public async Task RutaInexistente_Responde404ConLista()
    {
        await using var factory = CrearFactory($"Err404_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var resp = await client.GetAsync("/api/no-existe");

        await ErroresDelContratoAsync(resp, HttpStatusCode.NotFound, "RECURSO_NO_ENCONTRADO");
    }

    [Fact]
    public async Task MetodoNoPermitido_Responde405ConLista()
    {
        await using var factory = CrearFactory($"Err405_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "SERVICIO");

        var resp = await client.DeleteAsync("/api/recetas");

        await ErroresDelContratoAsync(resp, HttpStatusCode.MethodNotAllowed, "METODO_NO_PERMITIDO");
    }

    [Fact]
    public async Task ContenidoNoJson_Responde415ConLista()
    {
        await using var factory = CrearFactory($"Err415_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "SERVICIO");

        var resp = await client.PostAsync("/api/recetas", Json("{}", "text/plain"));

        await ErroresDelContratoAsync(resp, HttpStatusCode.UnsupportedMediaType, "TIPO_CONTENIDO_NO_SOPORTADO");
    }

    [Fact]
    public async Task SinToken_SigueRespondiendoNoAutenticado()
    {
        await using var factory = CrearFactory($"Err401_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var resp = await client.GetAsync("/api/existencias?claveMedicamento=010000104200");

        await ErroresDelContratoAsync(resp, HttpStatusCode.Unauthorized, "NO_AUTENTICADO");
    }
}
