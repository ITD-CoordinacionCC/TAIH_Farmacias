using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>Vigencia de la receta al recibirla en FAR-3: 72 horas la ordinaria y 90 días la resurtible.</summary>
public sealed class VigenciaRecetaTests
{
    [Theory]
    [InlineData("ORDINARIA", 0, "LISTA_PARA_RECOGER", null)]
    [InlineData("ORDINARIA", 4, "RECHAZADA", "72 horas")]
    [InlineData("RESURTIBLE", 30, "LISTA_PARA_RECOGER", null)]
    [InlineData("RESURTIBLE", 91, "RECHAZADA", "90 días")]
    public async Task RecibirReceta_RechazaLaQueYaSalioDeSuVigencia(string tipo, int diasDesdeEmision, string estado, string? motivo)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = $"Vigencia_{Guid.NewGuid():N}",
                ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado"
            })));
        var cliente = factory.CreateClient();
        var token = await cliente.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "consulta-externa",
            ["client_secret"] = "prueba"
        }));
        using (var tokenJson = JsonDocument.Parse(await token.Content.ReadAsStringAsync()))
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                tokenJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString());
        }

        var respuesta = await cliente.PostAsJsonAsync("/api/recetas", new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = $"CE-VIG-{tipo}-{diasDesdeEmision}",
                    pacienteUuid = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                    medicoPersonalUuid = "afcfc87c-6389-4d72-8916-a13ec498d5b3",
                    tipoReceta = tipo,
                    entregasAutorizadas = tipo == "RESURTIBLE" ? 3 : (int?)null,
                    alergiasValidadasExpediente = true,
                    fechaEmision = DateTime.Now.AddDays(-diasDesdeEmision).ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = new[]
                    {
                        new { claveMedicamento = "010000104200", dosis = "850 mg", viaAdministracion = "ORAL", cantidadSolicitada = 1 }
                    }
                }
            }
        });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var atributos = json.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal(estado, atributos.GetProperty("estado").GetString());
        if (motivo is null)
        {
            Assert.Equal(JsonValueKind.Null, atributos.GetProperty("motivoRechazo").ValueKind);
        }
        else
        {
            Assert.Contains(motivo, atributos.GetProperty("motivoRechazo").GetString());
        }
    }
}
