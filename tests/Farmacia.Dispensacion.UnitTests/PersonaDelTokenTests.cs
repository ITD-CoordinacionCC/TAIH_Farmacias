using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>
/// La Web pide el token con el personalUuid de quien inició sesión: la API debe registrar y autorizar a esa persona,
/// no a la cuenta "farmacia" con la que la Web se identifica.
/// </summary>
public sealed class PersonaDelTokenTests
{
    private const string Anestesiologo = "7b0c6c2e-3f4a-4d5b-9e8f-0a1b2c3d4e5f";
    private const string Auxiliar = "668d98d4-6014-49e2-b057-06a24b89c005";

    [Fact]
    public async Task ConciliarKit_LaAceptaSoloDelAnestesiologoQueTraeElToken()
    {
        await using var factory = CrearFactory();
        var quirofano = factory.CreateClient();
        await UsarTokenAsync(quirofano, "quirofano", "SERVICIO");

        var creado = await quirofano.PostAsJsonAsync("/api/despachos-hospitalarios", Sobre("despachoHospitalario", new
        {
            moduloOrigen = "QX",
            folioReferencia = "QX-KIT-PERSONA-1",
            pacienteUuid = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            personalUuid = Anestesiologo,
            tipoDespacho = "KIT_QUIRURGICO",
            tipoIntervencion = "Colecistectomía laparoscópica programada",
            camaOSala = "SALA-QX-02",
            alergiasValidadasExpediente = true,
            partidas = new[]
            {
                new { claveMedicamento = "010000210200", dosis = "10 mg", viaAdministracion = "INTRAVENOSA", cantidadSolicitada = 2 }
            }
        }));
        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        var folio = (await AtributosAsync(creado)).GetProperty("folioDespacho").GetString();

        var salida = await quirofano.PostAsJsonAsync($"/api/despachos-hospitalarios/{folio}/despachar",
            Sobre("despachoHospitalario", new { recibidoPor = "Enfermería quirúrgica" }));
        Assert.Equal(HttpStatusCode.OK, salida.StatusCode);

        var hoja = Sobre("conciliacionKit", new
        {
            hojaConsumoReferencia = "HOJA-QX-1",
            partidas = new[] { new { claveMedicamento = "010000210200", cantidadConsumida = 1 } }
        });

        var web = factory.CreateClient();
        await UsarTokenAsync(web, "farmacia", "FAR_AUXILIAR", Auxiliar);
        var ajeno = await web.PostAsJsonAsync($"/api/despachos-hospitalarios/{folio}/conciliar-consumo", hoja);
        Assert.Equal(HttpStatusCode.Forbidden, ajeno.StatusCode);
        Assert.Contains("ANESTESIOLOGO_NO_ASIGNADO", await ajeno.Content.ReadAsStringAsync());

        await UsarTokenAsync(web, "farmacia", "FAR_AUXILIAR", Anestesiologo);
        var propio = await web.PostAsJsonAsync($"/api/despachos-hospitalarios/{folio}/conciliar-consumo", hoja);
        Assert.Equal(HttpStatusCode.OK, propio.StatusCode);
        Assert.Equal("CONCILIADA", (await AtributosAsync(propio)).GetProperty("estado").GetString());
    }

    [Fact]
    public async Task ValidarDerechos_RegistraALaPersonaDelTokenYSinEllaAlSujeto()
    {
        await using var factory = CrearFactory();
        var cliente = factory.CreateClient();
        var cuerpo = Sobre("derechoPaciente", new
        {
            pacienteUuid = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            numeroCedulaTrabajoSocial = "TS-2026-00412"
        });

        await UsarTokenAsync(cliente, "farmacia", "FAR_AUXILIAR", Auxiliar);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync("/api/derechos/validar", cuerpo)).StatusCode);

        await UsarTokenAsync(cliente, "consulta-externa", "SERVICIO");
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync("/api/derechos/validar", cuerpo)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var usuarios = await db.ValidacionesDerecho
            .OrderBy(v => v.FechaValidacion)
            .Select(v => v.UsuarioReferencia)
            .ToListAsync();

        Assert.Equal([Auxiliar, "consulta-externa"], usuarios);
    }

    private static WebApplicationFactory<Program> CrearFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = $"PersonaToken_{Guid.NewGuid():N}",
                ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado"
            })));

    private static async Task UsarTokenAsync(HttpClient cliente, string clientId, string rol, string? personalUuid = null)
    {
        var campos = new Dictionary<string, string> { ["client_id"] = clientId, ["client_secret"] = "prueba", ["rol"] = rol };
        if (personalUuid is not null)
        {
            campos["personal_uuid"] = personalUuid;
        }

        cliente.DefaultRequestHeaders.Authorization = null;
        var respuesta = await cliente.PostAsync("/api/auth/token", new FormUrlEncodedContent(campos));
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var token = (await AtributosAsync(respuesta)).GetProperty("accessToken").GetString();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static object Sobre(string tipo, object atributos) => new { data = new { type = tipo, attributes = atributos } };

    private static async Task<JsonElement> AtributosAsync(HttpResponseMessage respuesta)
    {
        using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }
}
