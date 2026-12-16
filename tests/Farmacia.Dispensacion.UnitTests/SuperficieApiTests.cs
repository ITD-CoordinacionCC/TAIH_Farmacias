using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Farmacia.Dispensacion.Api.Middleware;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>
/// La API externa (superficie Intermodular) publica solo lo que llaman los otros módulos; la interna publica todo.
/// </summary>
public sealed class SuperficieApiTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

    [Theory]
    [InlineData("POST", "/api/auth/token")]
    [InlineData("GET", "/salud")]
    [InlineData("GET", "/api/medicamentos")]
    [InlineData("GET", "/api/medicamentos/cambios")]
    [InlineData("GET", "/api/existencias")]
    [InlineData("POST", "/api/recetas")]
    [InlineData("GET", "/api/recetas/FAR-REC-261211-B4C5D9FD")]
    [InlineData("POST", "/api/derechos/validar")]
    [InlineData("POST", "/api/solicitudes-urgentes")]
    [InlineData("POST", "/api/despachos-hospitalarios")]
    [InlineData("GET", "/api/despachos-hospitalarios/FAR-DSP-261211-1B5E6233")]
    [InlineData("POST", "/api/despachos-hospitalarios/FAR-DSP-261211-1B5E6233/cancelar-snapshot")]
    [InlineData("POST", "/api/despachos-hospitalarios/FAR-DSP-261211-1B5E6233/conciliar-consumo")]
    [InlineData("POST", "/api/despachos-especializados")]
    [InlineData("GET", "/api/despachos-especializados/FAR-DES-1")]
    [InlineData("POST", "/api/devoluciones")]
    [InlineData("POST", "/api/reacciones-adversas")]
    [InlineData("GET", "/api/reacciones-adversas/FAR-SRAM-1")]
    [InlineData("POST", "/api/bitacora-envios/FAR-ENV-1/acuse")]
    [InlineData("POST", "/api/alternativas-terapeuticas/propuestas/FAR-ALT-1/autorizar")]
    public void RutasQueLlamanOtrosModulos_SonPublicas(string metodo, string ruta) =>
        Assert.True(SuperficieApiMiddleware.EsRutaPublica(metodo, ruta), $"{metodo} {ruta} debería estar en la API externa.");

    [Theory]
    [InlineData("GET", "/api/libro-control")]
    [InlineData("POST", "/api/libro-control/asientos")]
    [InlineData("POST", "/api/lotes")]
    [InlineData("POST", "/api/bajas-tecnicas")]
    [InlineData("GET", "/api/medicamentos/administracion")]
    [InlineData("POST", "/api/medicamentos")]
    [InlineData("GET", "/api/bitacora-envios")]
    [InlineData("POST", "/api/bitacora-envios/FAR-ENV-1/transito")]
    [InlineData("POST", "/api/despachos-hospitalarios/FAR-DSP-1/despachar")]
    [InlineData("POST", "/api/alternativas-terapeuticas/propuestas")]
    [InlineData("GET", "/api/demo/ultimos-folios")]
    [InlineData("GET", "/hubs/eventos")]
    // El método también cuenta: el acuse solo se recibe por POST.
    [InlineData("GET", "/api/bitacora-envios/FAR-ENV-1/acuse")]
    public void RutasDeOperacionInterna_NoSonPublicas(string metodo, string ruta) =>
        Assert.False(SuperficieApiMiddleware.EsRutaPublica(metodo, ruta), $"{metodo} {ruta} no debería estar en la API externa.");

    [Fact]
    public async Task ApiExterna_RespondeCambiosDelCatalogo_YOcultaElLibroDeControl()
    {
        await using var factory = CrearFactory("Intermodular");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await ObtenerTokenAsync(client, RolesFarmacia.Servicio));

        var cambios = await client.GetAsync("/api/medicamentos/cambios");
        var libro = await client.GetAsync("/api/libro-control");

        Assert.Equal(HttpStatusCode.OK, cambios.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, libro.StatusCode);
    }

    [Fact]
    public async Task ApiExterna_SinToken_PideAutenticacionEnLugarDeOcultarLaRuta()
    {
        await using var factory = CrearFactory("Intermodular");
        var client = factory.CreateClient();

        var acuse = await client.PostAsync("/api/bitacora-envios/FAR-ENV-1/acuse", null);

        Assert.Equal(HttpStatusCode.Unauthorized, acuse.StatusCode);
    }

    private static WebApplicationFactory<Program> CrearFactory(string superficie) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Api:Superficie"] = superficie,
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"Superficie_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

    private static async Task<string> ObtenerTokenAsync(HttpClient client, string rol)
    {
        var resp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "secreto-demo",
            ["rol"] = rol
        }));
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        return doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString()!;
    }
}
