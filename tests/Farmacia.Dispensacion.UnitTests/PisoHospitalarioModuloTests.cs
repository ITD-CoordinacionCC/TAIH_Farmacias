using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>Piso Hospitalario manda moduloOrigen PH; el contrato y Seguridad usan HOS. Farmacia acepta los dos.</summary>
public sealed class PisoHospitalarioModuloTests
{
    private const string Paciente = "5b7e2c41-9a3d-4f6e-8c1b-2d4f6a8b0c13";
    private const string Medico = "7c9e1a23-4b5d-4e6f-8a0b-1c2d3e4f5a6b";

    [Theory]
    [InlineData("PH")]
    [InlineData("ph")]
    [InlineData("HOS")]
    public void NormalizarModulo_PisoComoPhOHos_QuedaComoHos(string modulo)
    {
        Assert.True(ContratoNormalizer.EsModuloValido(modulo));
        Assert.Equal("HOS", ContratoNormalizer.NormalizarModulo(modulo));
    }

    [Fact]
    public async Task Receta_ConPh_SeRecibeYConHosEsLaMisma()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConTokenAsync(factory);

        var conPh = await client.PostAsJsonAsync("/api/recetas", Receta("PH"));
        Assert.Equal(HttpStatusCode.Created, conPh.StatusCode);

        // El mismo folio de Piso con el código del contrato no duplica la receta.
        var conHos = await client.PostAsJsonAsync("/api/recetas", Receta("HOS"));
        Assert.Equal(HttpStatusCode.OK, conHos.StatusCode);

        Assert.Equal(await FolioAsync(conPh, "folioReceta"), await FolioAsync(conHos, "folioReceta"));
    }

    [Fact]
    public async Task DosisUnitaria_ComoLaMandaPiso_SeRecibe()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConTokenAsync(factory);
        var inicioVentana = DateTimeOffset.UtcNow;

        // Cuerpo de Piso: además de los campos del contrato trae habitacion, cama y otros que se ignoran.
        var cuerpo = new
        {
            data = new
            {
                type = "despachoHospitalario",
                attributes = new
                {
                    moduloOrigen = "PH",
                    folioReferencia = "PH-MED-2026-000021",
                    tipoSolicitud = "DOSIS_UNITARIA",
                    tipoDespacho = "UNIDOSIS_SDU",
                    camaOSala = "204-B",
                    pacienteUuid = Paciente,
                    habitacion = "204",
                    cama = "B",
                    solicitanteUuid = Medico,
                    medicoPersonalUuid = Medico,
                    prioridad = "NORMAL",
                    ventanaInicioUtc = inicioVentana,
                    ventanaFinUtc = inicioVentana.AddHours(24),
                    versionOrdenes = "v1",
                    partidas = new[]
                    {
                        new
                        {
                            claveMedicamento = "010.000.0104.00",
                            dosis = "500 mg",
                            viaAdministracion = "ORAL",
                            frecuenciaHoras = (int?)8,
                            duracionDias = (int?)1,
                            ordenUuid = "orden-ph-1",
                            cantidadSolicitada = 3
                        }
                    }
                }
            }
        };

        var respuesta = await client.PostAsJsonAsync("/api/despachos-hospitalarios", cuerpo);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(await FolioAsync(respuesta, "folioDespacho")));
    }

    private static object Receta(string modulo) => new
    {
        data = new
        {
            type = "receta",
            attributes = new
            {
                moduloOrigen = modulo,
                folioReferencia = "PH-MED-2026-000020",
                pacienteUuid = Paciente,
                medicoPersonalUuid = Medico,
                cedulaMedico = "1234567",
                tipoReceta = "ORDINARIA",
                fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                partidas = new[]
                {
                    new
                    {
                        claveMedicamento = "010.000.0104.00",
                        dosis = "500 mg",
                        viaAdministracion = "ORAL",
                        frecuenciaHoras = 8,
                        duracionDias = 5,
                        cantidadSolicitada = 1
                    }
                }
            }
        }
    };

    private static WebApplicationFactory<Program> CrearFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = $"Piso_{Guid.NewGuid():N}",
                ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado",
                ["Modulos:Expediente:Modo"] = "Simulado"
            })));

    private static async Task<HttpClient> ClienteConTokenAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var token = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "piso",
            ["client_secret"] = "secreto-piso",
            ["rol"] = "SERVICIO"
        }));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await FolioAsync(token, "accessToken"));
        return client;
    }

    private static async Task<string?> FolioAsync(HttpResponseMessage respuesta, string campo)
    {
        using var json = await JsonDocument.ParseAsync(await respuesta.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty(campo).GetString();
    }
}
