using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class InteraccionesDuplicidadesTests
{
    private const string LlaveJwt = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

    private static async Task<ServiceProvider> CrearContenedorAsync(string dbName)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = dbName,
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config, dbName);

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await DatabaseSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<IWriteDbContext>());
        return provider;
    }

    private static WebApplicationFactory<Program> CrearFactory(string dbName) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = dbName,
                    ["Jwt:Llave"] = LlaveJwt,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado"
                });
            });
        });

    [Fact]
    public async Task RecibirReceta_ConInteraccionYDuplicidad_NoBloqueaYRegistraEvaluacionClinica()
    {
        await using var provider = await CrearContenedorAsync($"InterMisma_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        // Metformina (010000104200) + Iohexol (010000412200) tienen interacción GRAVE sembrada + duplicidad de Metformina
        var receta = await sender.Send(new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-INTER-001",
            PacienteUuid: "pac-inter-001",
            MedicoPersonalUuid: "med-1",
            CedulaMedico: "1234567",
            CedulaTrabajoSocial: null,
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas:
            [
                new PartidaRecetaItem("010.000.1042.00", "850 mg", "ORAL", 12, 10, 5),
                new PartidaRecetaItem("010.000.4122.00", "50 mL", "INTRAVENOSA", null, null, 1),
                new PartidaRecetaItem("010000104200", "850 mg", "ORAL", 12, 10, 5)
            ]));

        // Regla estricta: NO bloquea la dispensación de la receta
        Assert.Equal(EstadoReceta.ListaParaRecoger, receta.Estado);
        Assert.Contains(receta.ObservacionesClinicas, o => o.Contains("Alerta de interacción [GRAVE]", StringComparison.Ordinal));
        Assert.Contains(receta.ObservacionesClinicas, o => o.Contains("Duplicidad en partidas", StringComparison.Ordinal));

        var evaluaciones = await sender.Send(new ConsultarEvaluacionesRecetaQuery(receta.FolioReceta));
        var eval = Assert.Single(evaluaciones);
        Assert.Equal(ResultadoEvaluacionClinica.RequiereRevision, eval.Resultado);
        Assert.True(eval.InteraccionesDetectadas);
        Assert.True(eval.DuplicidadesDetectadas);
        Assert.True(await readDb.ReglasInteracciones.CountAsync() >= 3);
    }

    [Fact]
    public async Task RecibirReceta_MismoMedicamentoEnMenosDe24h_DetectaDuplicidadEntreRecetas()
    {
        await using var provider = await CrearContenedorAsync($"Inter24h_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var primera = await sender.Send(new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-DUP-24H-1",
            PacienteUuid: "pac-dup-24h",
            MedicoPersonalUuid: "med-1",
            CedulaMedico: "778899",
            CedulaTrabajoSocial: null,
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now.AddHours(-2),
            Partidas: [new PartidaRecetaItem("010000010400", "500 mg", "ORAL", 8, 3, 6)]));

        var segunda = await sender.Send(new RecibirRecetaCommand(
            ModuloOrigen: "URG",
            FolioReferencia: "URG-DUP-24H-2",
            PacienteUuid: "pac-dup-24h",
            MedicoPersonalUuid: "med-1",
            CedulaMedico: "778899",
            CedulaTrabajoSocial: null,
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas: [new PartidaRecetaItem("010.000.0104.00", "500 mg", "ORAL", 8, 3, 4)]));

        Assert.Equal(EstadoReceta.ListaParaRecoger, segunda.Estado);
        Assert.Contains(segunda.ObservacionesClinicas, o =>
            o.Contains("duplicidad terapéutica", StringComparison.OrdinalIgnoreCase) && o.Contains(primera.FolioReceta));

        var evalSegunda = Assert.Single(await sender.Send(new ConsultarEvaluacionesRecetaQuery(segunda.FolioReceta)));
        Assert.True(evalSegunda.DuplicidadesDetectadas);
        Assert.Equal(ResultadoEvaluacionClinica.RequiereRevision, evalSegunda.Resultado);
    }

    [Fact]
    public async Task EndpointsValidacionClinicaYFraccionControladoFar1_CumplenContrato()
    {
        await using var factory = CrearFactory($"ApiInter_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var tokenResp = await client.PostAsJsonAsync("/api/auth/token", new
        {
            client_id = "farmacia",
            client_secret = "secreto",
            rol = RolesFarmacia.Farmaceutico
        });
        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 1. Verificar corrección FAR-1: Morfina debe devolver FRACCION_II según CONTRATO-HOSPITAL.md
        var far1 = await client.GetAsync("/api/medicamentos?claveMedicamento=010000210200");
        Assert.Equal(HttpStatusCode.OK, far1.StatusCode);
        using var far1Json = await JsonDocument.ParseAsync(await far1.Content.ReadAsStreamAsync());
        var morfina = far1Json.RootElement.GetProperty("data").GetProperty("attributes")[0];
        Assert.True(morfina.GetProperty("esControlado").GetBoolean());
        Assert.Equal("FRACCION_II", morfina.GetProperty("fraccionControlado").GetString());

        // 2. Listar catálogo de reglas de interacción
        var reglasResp = await client.GetAsync("/api/validacion-clinica/reglas-interacciones");
        Assert.Equal(HttpStatusCode.OK, reglasResp.StatusCode);
        using var reglasJson = await JsonDocument.ParseAsync(await reglasResp.Content.ReadAsStreamAsync());
        Assert.True(reglasJson.RootElement.GetProperty("data").GetProperty("attributes").GetArrayLength() >= 3);

        // 3. Evaluar interacciones bajo demanda (Propofol + Epinefrina -> MODERADA)
        var evalResp = await client.PostAsJsonAsync("/api/validacion-clinica/interacciones", new
        {
            data = new
            {
                type = "evaluacionClinica",
                attributes = new
                {
                    pacienteUuid = "pac-eval-http",
                    folioReceta = (string?)null,
                    evaluadoPor = "farmaceutico-1",
                    partidas = new[]
                    {
                        new { claveMedicamento = "010.000.0242.00" },
                        new { claveMedicamento = "010.000.0611.00" }
                    }
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, evalResp.StatusCode);
        using var evalJson = await JsonDocument.ParseAsync(await evalResp.Content.ReadAsStreamAsync());
        var attrs = evalJson.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("evaluacionClinica", evalJson.RootElement.GetProperty("data").GetProperty("type").GetString());
        Assert.Equal("REQUIERE_REVISION", attrs.GetProperty("resultado").GetString());
        Assert.True(attrs.GetProperty("tieneAlertas").GetBoolean());
        Assert.Equal(1, attrs.GetProperty("interacciones").GetArrayLength());
    }
}
