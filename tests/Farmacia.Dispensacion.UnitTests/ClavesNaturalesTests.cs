using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>
/// La auditoría física, los traspasos y el consumo de carro aceptan nombres de almacén y clave + número de lote (el
/// contrato pide no mandar IDs de la base), y el catálogo y las equivalencias se pueden listar para editarlos.
/// </summary>
public sealed class ClavesNaturalesTests
{
    private const string Paracetamol = "010000010400";
    private const string Metformina = "010000104200";
    private const string PersonalUuid = "2fdc5630-c0ad-4fcf-a786-0c433f5dbde3";

    private static WebApplicationFactory<Program> CrearFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = $"ClavesNaturales_{Guid.NewGuid():N}",
                ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado"
            })));

    private static async Task<HttpClient> ClienteConRolAsync(WebApplicationFactory<Program> factory, string rol)
    {
        var client = factory.CreateClient();
        var respuesta = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "secreto",
            ["rol"] = rol,
            ["personal_uuid"] = PersonalUuid
        }));
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string ruta, string tipo, object atributos) =>
        client.PostAsJsonAsync(ruta, new { data = new { type = tipo, attributes = atributos } });

    private static async Task<JsonElement> AtributosAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }

    private static async Task<string> CodigoErrorAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("errors")[0].GetProperty("code").GetString()!;
    }

    [Fact]
    public async Task Auditoria_PorNombreDeAlmacen_GeneraLaHojaDeConteo()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var respuesta = await PostAsync(client, "/api/auditorias-inventario", "auditoriaInventario",
            new { almacen = "farmacia central", creadoPor = "supervisor-01" });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var hoja = await AtributosAsync(respuesta);
        Assert.StartsWith("FAR-", hoja.GetProperty("folio").GetString());
        Assert.NotEmpty(hoja.GetProperty("renglones").EnumerateArray());
    }

    [Fact]
    public async Task Auditoria_AlmacenInexistente_Responde404()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var respuesta = await PostAsync(client, "/api/auditorias-inventario", "auditoriaInventario",
            new { almacen = "Bodega Inexistente", creadoPor = "supervisor-01" });

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("ALMACEN_NO_ENCONTRADO", await CodigoErrorAsync(respuesta));
    }

    [Fact]
    public async Task TraspasoYConsumoDeCarro_PorClaveLoteYNombresDeAlmacen()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var traspaso = await PostAsync(client, "/api/traspasos-internos", "transferencia", new
        {
            claveMedicamento = Paracetamol,
            numeroLote = "LOT-PAR-2026A",
            almacenOrigen = "Farmacia Central",
            almacenDestino = "Subalmacén Urgencias",
            cantidad = 10,
            referenciaUnica = "TRA-PRUEBA-1",
            personalUuid = PersonalUuid
        });
        Assert.Equal(HttpStatusCode.Created, traspaso.StatusCode);
        Assert.Equal(10, (await AtributosAsync(traspaso)).GetProperty("cantidad").GetInt32());

        var consumo = await PostAsync(client, "/api/traspasos-internos/consumos-carro", "consumoCarro", new
        {
            almacenDestino = "Subalmacén Urgencias",
            referenciaConsumo = "CON-PRUEBA-1",
            personalUuid = PersonalUuid,
            partidas = new[] { new { claveMedicamento = Paracetamol, cantidad = 3 } }
        });
        Assert.Equal(HttpStatusCode.Created, consumo.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace((await AtributosAsync(consumo)).GetProperty("folioReposicion").GetString()));
    }

    [Fact]
    public async Task Traspaso_LoteInexistente_Responde404()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConRolAsync(factory, "FAR_SUPERVISOR");

        var respuesta = await PostAsync(client, "/api/traspasos-internos", "transferencia", new
        {
            claveMedicamento = Paracetamol,
            numeroLote = "LOT-NO-EXISTE",
            almacenOrigen = "Farmacia Central",
            almacenDestino = "Subalmacén Urgencias",
            cantidad = 1,
            referenciaUnica = "TRA-PRUEBA-2",
            personalUuid = PersonalUuid
        });

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("LOTE_NO_ENCONTRADO", await CodigoErrorAsync(respuesta));
    }

    [Fact]
    public async Task CatalogoDeAdministracion_TraeElIdentificadorYSoloLoVeElFarmaceuticoOElResponsable()
    {
        await using var factory = CrearFactory();
        var farmaceutico = await ClienteConRolAsync(factory, "FAR_FARMACEUTICO");
        var auxiliar = await ClienteConRolAsync(factory, "FAR_AUXILIAR");

        var respuesta = await farmaceutico.GetAsync("/api/medicamentos/administracion?busqueda=metformina");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var medicamento = Assert.Single((await AtributosAsync(respuesta)).EnumerateArray());
        Assert.True(medicamento.GetProperty("id").GetInt64() > 0);
        Assert.Equal(Metformina, medicamento.GetProperty("claveInstitucional").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await auxiliar.GetAsync("/api/medicamentos/administracion")).StatusCode);
    }

    [Fact]
    public async Task CatalogoDeAlternativas_ListaLasEquivalenciasConfiguradas()
    {
        await using var factory = CrearFactory();
        var client = await ClienteConRolAsync(factory, "FAR_FARMACEUTICO");

        var alta = await PostAsync(client, "/api/alternativas-terapeuticas/catalogo", "alternativaTerapeutica", new
        {
            claveOrigen = Metformina,
            claveAlternativa = Paracetamol,
            justificacion = "Equivalencia de prueba",
            requiereAutorizacionMedica = true
        });
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);

        var lista = await client.GetAsync($"/api/alternativas-terapeuticas/catalogo?claveOrigen={Metformina}");
        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        var equivalencias = (await AtributosAsync(lista)).EnumerateArray().ToList();
        Assert.Contains(equivalencias, e => e.GetProperty("claveAlternativa").GetString() == Paracetamol && e.GetProperty("id").GetInt64() > 0);
        Assert.All(equivalencias, e => Assert.Equal(Metformina, e.GetProperty("claveOrigen").GetString()));
    }
}
