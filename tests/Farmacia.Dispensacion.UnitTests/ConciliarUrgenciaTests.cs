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
/// La Web manda la conciliación de una urgencia con el envoltorio del contrato ({ data: { attributes } }). Si la API
/// ignorara ese cuerpo, una urgencia que llegó sin precinto nunca se podría conciliar desde la Web.
/// </summary>
public sealed class ConciliarUrgenciaTests
{
    private const string Auxiliar = "668d98d4-6014-49e2-b057-06a24b89c005";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConciliarUrgenciaSinPrecinto_LeeElCuerpoConYSinEnvoltorio(bool conEnvoltorio)
    {
        await using var factory = CrearFactory();
        var cliente = factory.CreateClient();
        await UsarTokenAsync(cliente, Auxiliar);

        var creada = await cliente.PostAsJsonAsync("/api/solicitudes-urgentes", Sobre("solicitudUrgente", new
        {
            moduloOrigen = "URG",
            folioReferencia = $"URG-SIN-PRECINTO-{conEnvoltorio}",
            pacienteUuid = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            ubicacionDestino = "CARRO_ROJO_URG_01",
            prioridad = "STAT",
            partidas = new[] { new { claveMedicamento = "010000010400", cantidadSolicitada = 1 } }
        }));
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        var folio = (await AtributosAsync(creada)).GetProperty("folioDespacho").GetString();

        var atributos = new
        {
            precintoId = "PREC-URG-777",
            fechaAperturaPrecinto = DateTimeOffset.UtcNow.AddMinutes(-30),
            observaciones = "Carro rojo revisado"
        };
        object cuerpo = conEnvoltorio ? Sobre("conciliacionUrgencia", atributos) : atributos;

        var conciliada = await cliente.PostAsJsonAsync($"/api/urgencias/{folio}/conciliar", cuerpo);

        Assert.Equal(HttpStatusCode.OK, conciliada.StatusCode);
        Assert.Equal("CONCILIADA", (await AtributosAsync(conciliada)).GetProperty("estadoConciliacion").GetString());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var fila = await db.SolicitudesUrgentes.SingleAsync();
        Assert.Equal("PREC-URG-777", fila.PrecintoId);
        Assert.Equal(Auxiliar, fila.ConciliadoPor);
        Assert.Contains("Carro rojo revisado", fila.Observaciones);
    }

    private static WebApplicationFactory<Program> CrearFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = $"ConciliarUrgencia_{Guid.NewGuid():N}",
                ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                ["Modulos:Almacen:Modo"] = "Simulado"
            })));

    private static async Task UsarTokenAsync(HttpClient cliente, string personalUuid)
    {
        var respuesta = await cliente.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "prueba",
            ["rol"] = "FAR_AUXILIAR",
            ["personal_uuid"] = personalUuid
        }));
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
