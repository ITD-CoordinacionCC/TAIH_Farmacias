using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Api.Swagger;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>Ejemplos de Swagger, registro de folios y datos extra de la demostración.</summary>
public sealed class EjemplosDemoTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

    [Fact]
    public async Task Swagger_TraeAuthorizeRolesYEjemplosListosParaProbar()
    {
        await using var fabrica = CrearApi();
        var cliente = fabrica.CreateClient();

        using var doc = JsonDocument.Parse(await cliente.GetStringAsync("/swagger/v1/swagger.json"));
        var raiz = doc.RootElement;

        Assert.True(raiz.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));

        var recetas = raiz.GetProperty("paths").GetProperty("/api/recetas").GetProperty("post");
        var ejemplos = recetas.GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("examples");
        Assert.Equal(3, ejemplos.EnumerateObject().Count());
        var ordinaria = ejemplos.GetProperty("Receta ordinaria").GetProperty("value").GetProperty("data").GetProperty("attributes");
        Assert.StartsWith("CE-DEMO-", ordinaria.GetProperty("folioReferencia").GetString());
        Assert.Contains("Rol del token", recetas.GetProperty("description").GetString());

        // Endpoint que lee el cuerpo a mano: Swagger no lo conocía y ahora trae su ejemplo.
        var traspaso = raiz.GetProperty("paths").GetProperty("/api/traspasos-internos").GetProperty("post")
            .GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("example");
        Assert.Equal("Farmacia Central", traspaso.GetProperty("data").GetProperty("attributes").GetProperty("almacenOrigen").GetString());

        var existencias = raiz.GetProperty("paths").GetProperty("/api/existencias").GetProperty("get").GetProperty("parameters")
            .EnumerateArray().Single(p => p.GetProperty("name").GetString() == "claveMedicamento");
        Assert.Equal("010000415000", existencias.GetProperty("example").GetString());
    }

    [Fact]
    public async Task Swagger_ProponeEnLaRutaElUltimoFolioQueRegresoLaApi()
    {
        await using var fabrica = CrearApi();
        var cliente = fabrica.CreateClient();
        var token = await ObtenerTokenAsync(cliente, RolesFarmacia.Auxiliar);

        using var solicitud = new HttpRequestMessage(HttpMethod.Post, "/api/recetas");
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        solicitud.Content = JsonContent.Create(new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE", folioReferencia = "CE-PRUEBA-SWAGGER", pacienteUuid = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                    medicoPersonalUuid = "22222222-2222-4222-8222-222222222222",
                    cedulaMedico = "12345678", tipoReceta = "ORDINARIA", alergiasValidadasExpediente = true,
                    partidas = new[] { new { claveMedicamento = "010000010400", dosis = "500 mg", viaAdministracion = "ORAL", frecuenciaHoras = 8, duracionDias = 3, cantidadSolicitada = 2 } }
                }
            }
        });
        var respuesta = await cliente.SendAsync(solicitud);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        using var creada = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var folio = creada.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString();

        using var doc = JsonDocument.Parse(await cliente.GetStringAsync("/swagger/v1/swagger.json"));
        var parametro = doc.RootElement.GetProperty("paths").GetProperty("/api/recetas/{folioReceta}/entregar").GetProperty("post")
            .GetProperty("parameters").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "folioReceta");
        Assert.Equal(folio, parametro.GetProperty("example").GetString());
    }

    [Fact]
    public void RegistroFolios_GuardaSoloFoliosDeFarmaciaYUsaElPrimeroDeLasListas()
    {
        var registro = new RegistroFoliosDemo();

        registro.Capturar("/api/validacion-clinica/interacciones", Json("""{"data":{"attributes":{"folioReceta":"VAL-DEMO-1"}}}"""));
        Assert.Null(registro.Obtener("folioReceta"));

        registro.Capturar("/api/recetas", Json("""{"data":{"attributes":{"folioReceta":"FAR-REC-1","foliosVales":["FAR-VAL-9"]}}}"""));
        Assert.Equal("FAR-REC-1", registro.ObtenerParaRuta("/api/recetas", "folioReceta"));
        Assert.Equal("FAR-VAL-9", registro.ObtenerParaRuta("/api/vales", "folioVale"));

        registro.Capturar("/api/bitacora-envios", Json("""{"data":{"attributes":[{"folio":"FAR-ESP-2"},{"folio":"FAR-ESP-1"}]}}"""));
        Assert.Equal("FAR-ESP-2", registro.ObtenerParaRuta("/api/bitacora-envios", "folio"));

        // Un "id" solo se propone en su propia ruta, no en la de otro catálogo.
        registro.Capturar("/api/medicamentos", Json("""{"data":{"attributes":{"id":7}}}"""));
        Assert.Equal("7", registro.ObtenerParaRuta("/api/medicamentos", "id"));
        Assert.Null(registro.ObtenerParaRuta("/api/validacion-clinica/alertas-lasa", "id"));
    }

    [Fact]
    public async Task EscenarioDemo_AgregaInsulinaNphYLotesPorCaducarSinDuplicar()
    {
        var nombre = $"EscenarioDemo_{Guid.NewGuid():N}";
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["UseInMemoryDatabase"] = "true", ["InMemoryDatabaseName"] = nombre })
            .Build();
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddApplication();
        servicios.AddInfrastructure(configuracion, nombre);
        await using var proveedor = servicios.BuildServiceProvider();
        using var alcance = proveedor.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<IWriteDbContext>();

        await DatabaseSeeder.SeedAsync(db);
        await DatabaseSeeder.SembrarEscenarioDemoAsync(db);
        await DatabaseSeeder.SembrarEscenarioDemoAsync(db);

        Assert.Single(await db.Medicamentos.Where(m => m.ClaveInstitucional == "010000105000").ToListAsync());
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var colores = await db.Lotes
            .Where(l => l.NumeroLote == "LOT-PAR-2025R" || l.NumeroLote == "LOT-MET-2025Y")
            .Select(l => l.FechaCaducidad)
            .ToListAsync();
        Assert.Equivalent(new[] { ColorSemaforo.Rojo, ColorSemaforo.Amarillo }, colores.Select(f => ColorSemaforo.Clasificar(f, hoy)));
        var loteEpinefrina = await db.Lotes.SingleAsync(l => l.NumeroLote == "LOT-EPI-2026A");
        Assert.Equal(2, await db.Existencias.CountAsync(e => e.LoteId == loteEpinefrina.LoteId));
    }

    private static WebApplicationFactory<Program> CrearApi() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = $"ApiEjemplos_{Guid.NewGuid():N}",
                ["Jwt:Llave"] = LlaveJwtPruebas,
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado",
                ["Caducidades:EvaluacionAutomatica"] = "false",
                ["Requerimientos:ConsolidacionAutomatica"] = "false"
            })));

    private static async Task<string> ObtenerTokenAsync(HttpClient cliente, string rol)
    {
        var respuesta = await cliente.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia", ["client_secret"] = "secreto-demo", ["rol"] = rol
        }));
        respuesta.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString()!;
    }

    private static ReadOnlySpan<byte> Json(string texto) => Encoding.UTF8.GetBytes(texto);
}
