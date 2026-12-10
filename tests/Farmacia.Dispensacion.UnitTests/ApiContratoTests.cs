using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class ApiContratoTests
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

    [Fact]
    public async Task Existencias_SinToken_Retorna401ConFormatoErrorsDelContrato()
    {
        await using var factory = CrearFactory($"ApiAuth401_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var resp = await client.GetAsync("/api/existencias?claveMedicamento=010000104200");

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        using var json = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        Assert.True(json.RootElement.TryGetProperty("errors", out var errors));
        Assert.Equal("NO_AUTENTICADO", errors[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task FlujoCompleto_TokenJwtConsultaExistenciasYRecibirRecetaIdempotente_CumpleContrato()
    {
        await using var factory = CrearFactory($"ApiFlujo_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        // 1. Obtener token según Sección 4 de CONTRATO-HOSPITAL.md
        var tokenReq = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "consulta-externa",
            ["client_secret"] = "secreto-demo",
            ["rol"] = "SERVICIO"
        });

        var tokenResp = await client.PostAsync("/api/auth/token", tokenReq);
        Assert.Equal(HttpStatusCode.OK, tokenResp.StatusCode);

        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 2. Consultar existencias (FAR-2)
        var stockResp = await client.GetAsync("/api/existencias?claveMedicamento=010000104200");
        Assert.Equal(HttpStatusCode.OK, stockResp.StatusCode);

        // 3. Enviar receta (FAR-3) -> 201 Created en primer intento, 200 OK si se repite
        var recetaBody = new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-2026-9901",
                    pacienteUuid = "11111111-1111-1111-1111-111111111111",
                    medicoPersonalUuid = "22222222-2222-2222-2222-222222222222",
                    cedulaMedico = "7654321",
                    cedulaTrabajoSocial = "TS-2026-00412",
                    nssCurp = (string?)null,
                    tipoReceta = "ORDINARIA",
                    entregasAutorizadas = (int?)null,
                    alergiasValidadasExpediente = true,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = new[]
                    {
                        new
                        {
                            claveMedicamento = "010000104200",
                            dosis = "850 mg",
                            viaAdministracion = "ORAL",
                            frecuenciaHoras = 12,
                            duracionDias = 15,
                            cantidadSolicitada = 30
                        }
                    }
                }
            }
        };

        var crearResp = await client.PostAsJsonAsync("/api/recetas", recetaBody);
        Assert.Equal(HttpStatusCode.Created, crearResp.StatusCode);

        var repetidaResp = await client.PostAsJsonAsync("/api/recetas", recetaBody);
        Assert.Equal(HttpStatusCode.OK, repetidaResp.StatusCode);

        using var crearJson = await JsonDocument.ParseAsync(await crearResp.Content.ReadAsStreamAsync());
        using var repetidaJson = await JsonDocument.ParseAsync(await repetidaResp.Content.ReadAsStreamAsync());
        var folio1 = crearJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString();
        var folio2 = repetidaJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString();
        Assert.Equal(folio1, folio2);

        // 4. Consultar estado con GET /api/recetas/{folioReceta} (FAR-4)
        var getResp = await client.GetAsync($"/api/recetas/{folio1}");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
    }

    [Fact]
    public async Task RecibirReceta_ConDatosInvalidos_Retorna400ConFormatoErrors()
    {
        await using var factory = CrearFactory($"Api400_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var tokenResp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "secreto",
            ["rol"] = "FAR_FARMACEUTICO"
        }));
        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var invalido = new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-INV-1",
                    pacienteUuid = "pac-1",
                    medicoPersonalUuid = "med-1",
                    cedulaMedico = "123",
                    tipoReceta = "ORDINARIA",
                    alergiasValidadasExpediente = false,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = Array.Empty<object>()
                }
            }
        };

        var resp = await client.PostAsJsonAsync("/api/recetas", invalido);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        using var json = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        Assert.True(json.RootElement.TryGetProperty("errors", out var errors));
        Assert.Equal("DATOS_INVALIDOS", errors[0].GetProperty("code").GetString());
    }
}
