using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>FAR-2 devuelve las equivalencias activas que tienen existencia.</summary>
public sealed class ExistenciasAlternativasTests
{
    private const string Morfina = "010000210200";
    private const string Paracetamol = "010000010400";
    private const string Epinefrina = "010000061100";
    private const string Hidromorfona = "010000213200";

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

    [Fact]
    public async Task Existencias_IncluyeSoloAlternativasActivasConExistencia()
    {
        await using var factory = CrearFactory($"ExistAlt_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "FAR_FARMACEUTICO");
        await CrearEquivalenciaAsync(client, Morfina, Paracetamol, activa: true);
        await CrearEquivalenciaAsync(client, Morfina, Epinefrina, activa: false);
        await CrearEquivalenciaAsync(client, Morfina, Hidromorfona, activa: true);

        var alternativas = await AlternativasAsync(client, "010.000.2102.00");

        var alternativa = Assert.Single(alternativas.EnumerateArray());
        Assert.Equal(Paracetamol, alternativa.GetProperty("claveMedicamento").GetString());
        Assert.Equal("Paracetamol", alternativa.GetProperty("nombreGenerico").GetString());
        Assert.True(alternativa.GetProperty("cantidadDisponible").GetInt32() > 0);
    }

    [Fact]
    public async Task Existencias_SinEquivalenciasDevuelveListaVacia()
    {
        await using var factory = CrearFactory($"ExistSinAlt_{Guid.NewGuid():N}");
        var client = await ClienteConRolAsync(factory, "FAR_FARMACEUTICO");

        var alternativas = await AlternativasAsync(client, "010000104200");

        Assert.Equal(JsonValueKind.Array, alternativas.ValueKind);
        Assert.Equal(0, alternativas.GetArrayLength());
    }

    private static async Task CrearEquivalenciaAsync(HttpClient client, string claveOrigen, string claveAlternativa, bool activa)
    {
        var resp = await client.PostAsJsonAsync("/api/alternativas-terapeuticas/catalogo", new
        {
            data = new
            {
                type = "alternativaTerapeutica",
                attributes = new
                {
                    claveOrigen,
                    claveAlternativa,
                    justificacion = "Prueba",
                    requiereAutorizacionMedica = true,
                    activa
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
    }

    private static async Task<JsonElement> AlternativasAsync(HttpClient client, string clave)
    {
        var resp = await client.GetAsync($"/api/existencias?claveMedicamento={clave}");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var json = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("alternativas").Clone();
    }
}
