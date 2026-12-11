using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class AutenticacionSeguridadTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

    // Existencias admite al auxiliar; las bajas técnicas solo al supervisor (404 = pasó la autorización).
    private const string RutaDeAuxiliar = "/api/existencias?claveMedicamento=010000104200";
    private const string RutaDeSupervisor = "/api/bajas-tecnicas/FAR-BAJA-NOEXISTE";

    private static WebApplicationFactory<Program> CrearFactory(string urlSeguridad, string modo = "Http") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"AuthSeg_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:Seguridad:Modo"] = modo,
                    ["Modulos:Seguridad:UrlBase"] = urlSeguridad,
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

    [Fact]
    public async Task TokenDeSeguridad_Rs256_SeAceptaConLosNombresDeRolDeSeguridad()
    {
        await using var seguridad = await SeguridadFalsa.IniciarAsync();
        await using var factory = CrearFactory(seguridad.Url);
        var client = factory.CreateClient();

        var auxiliar = seguridad.FirmarToken("FAR_AUXILIAR_FARMACIA");
        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(client, RutaDeAuxiliar, auxiliar));
        Assert.Equal(HttpStatusCode.Forbidden, await ConsultarAsync(client, RutaDeSupervisor, auxiliar));

        var supervisor = seguridad.FirmarToken("EXP_MEDICO", "FAR_SUPERVISOR_FARMACIA");
        Assert.Equal(HttpStatusCode.NotFound, await ConsultarAsync(client, RutaDeSupervisor, supervisor));

        // Un rol de otro módulo se autentica, pero no tiene permiso en Farmacia
        Assert.Equal(HttpStatusCode.Forbidden, await ConsultarAsync(client, RutaDeAuxiliar, seguridad.FirmarToken("EXP_MEDICO")));
        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(client, RutaDeAuxiliar, seguridad.FirmarToken("SERVICIO")));

        Assert.Equal(HttpStatusCode.Unauthorized,
            await ConsultarAsync(client, RutaDeAuxiliar, SeguridadFalsa.FirmarConOtraLlave("SERVICIO")));
    }

    [Fact]
    public async Task ConSeguridadActivada_LosTokensConLaLlaveComunSiguenValiendo()
    {
        await using var seguridad = await SeguridadFalsa.IniciarAsync();
        await using var factory = CrearFactory(seguridad.Url);
        var client = factory.CreateClient();

        var resp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "consulta-externa",
            ["client_secret"] = "secreto-demo",
            ["rol"] = "SERVICIO"
        }));
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        var token = doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString()!;

        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(client, RutaDeAuxiliar, token));
        Assert.Equal(HttpStatusCode.Unauthorized, await ConsultarAsync(client, RutaDeAuxiliar, "no-es-un-token"));
        Assert.Equal(HttpStatusCode.Unauthorized, await ConsultarAsync(client, RutaDeAuxiliar, "a.b.c"));
    }

    [Theory]
    [InlineData("Simulado")] // Seguridad sin activar: no se aceptan sus tokens
    [InlineData("Http")]     // Seguridad activada pero apagada: 401, no un error del servidor
    public async Task TokenRs256_SinPoderVerificarlo_Responde401(string modo)
    {
        await using var factory = CrearFactory("http://127.0.0.1:1", modo);

        var estado = await ConsultarAsync(factory.CreateClient(), RutaDeAuxiliar, SeguridadFalsa.FirmarConOtraLlave("SERVICIO"));

        Assert.Equal(HttpStatusCode.Unauthorized, estado);
    }

    private static async Task<HttpStatusCode> ConsultarAsync(HttpClient client, string ruta, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ruta);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await client.SendAsync(req);
        return resp.StatusCode;
    }
}
