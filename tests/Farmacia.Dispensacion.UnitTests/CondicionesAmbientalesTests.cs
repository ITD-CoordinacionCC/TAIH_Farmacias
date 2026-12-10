using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.CadenaFrio;
using Farmacia.Dispensacion.Application.Features.CondicionesAmbientales;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class CondicionesAmbientalesTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";
    private const string Central = "Farmacia Central";
    private const string Morfina = "010000210200";
    private const string Albumina = "010000382000";
    private const string Epinefrina = "010000061100";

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

    [Fact]
    public async Task LecturasAmbientales_Cdu18_AlertanDesviacionesYNoSeMezclanConCadenaDeFrio()
    {
        await using var provider = await CrearContenedorAsync($"Amb_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var conforme = await sender.Send(new RegistrarLecturaAmbientalCommand(
            Central, "AMB-01", 22.4m, 48m, 300m, DateTime.Now.AddHours(-1), "aux-uuid-1", null));
        Assert.Equal(EstadoCondicionAmbiental.Conforme, conforme.Estado);
        Assert.Empty(conforme.Alertas);

        var desviacion = await sender.Send(new RegistrarLecturaAmbientalCommand(
            "farmacia central", "AMB-01", 28.5m, 71m, null, null, null, "Falla de aire acondicionado"));
        Assert.Equal(EstadoCondicionAmbiental.Desviacion, desviacion.Estado);
        Assert.Equal([NormaAmbiental.TemperaturaFueraNorma, NormaAmbiental.HumedadFueraNorma], desviacion.Alertas);

        var alerta = await readDb.BitacoraIntermodular.SingleAsync(b => b.TipoOperacion == TipoOperacionBitacora.AlertaCondicionesAmbientales);
        Assert.False(alerta.Acuse);

        Assert.Equal(2, (await sender.Send(new ConsultarLecturasAmbientalesQuery(Central, null, null, false))).Count);
        Assert.Equal(28.5m, Assert.Single(await sender.Send(new ConsultarLecturasAmbientalesQuery(null, null, null, true))).Temperatura);

        // 22 °C ambiente no debe aparecer como excursión en el historial de red fría
        await sender.Send(new RegistrarLecturaFrioCommand(Central, "RF-02", 5m, null, null, null, null));
        var frio = Assert.Single(await sender.Send(new ConsultarLecturasFrioQuery(Central, null, null, false)));
        Assert.Equal(5m, frio.Temperatura);
        Assert.Empty(await sender.Send(new ConsultarLecturasFrioQuery(Central, null, null, true)));

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new RegistrarLecturaAmbientalCommand(
            Central, null, 20m, 120m, null, null, null, null)));
        var sinAlmacen = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new RegistrarLecturaAmbientalCommand(
            "Bodega X", null, 20m, 50m, null, null, null, null)));
        Assert.Equal("ALMACEN_NO_ENCONTRADO", sinAlmacen.Code);
    }

    [Fact]
    public async Task Fotoproteccion_Cdu18_DocumentaConformidadYRegistraIluminacion()
    {
        await using var provider = await CrearContenedorAsync($"Fot_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var conforme = await sender.Send(new VerificarFotoproteccionCommand(
            "010.000.0611.00", "LOT-EPI-2026A", "Subalmacén Urgencias", null, true, 150m, "farm-uuid-1", "Cajas ámbar cerradas"));
        Assert.StartsWith("FAR-FOT-", conforme.FolioVerificacion);
        Assert.Equal(EstadoCondicionAmbiental.Conforme, conforme.Resultado);
        Assert.Equal("Carro Rojo 1", conforme.UbicacionFisica); // tomada de la existencia
        Assert.True((await readDb.BitacoraIntermodular.SingleAsync(b => b.ReferenciaId == conforme.FolioVerificacion)).Acuse);

        var lux = Assert.Single(await sender.Send(new ConsultarLecturasAmbientalesQuery("Subalmacén Urgencias", null, null, false)));
        Assert.Equal(150m, lux.Iluminacion);

        var noConforme = await sender.Send(new VerificarFotoproteccionCommand(
            Epinefrina, "LOT-EPI-2026A", "Subalmacén Urgencias", "Carro Rojo 1", false, null, "farm-uuid-1", "Ampolletas fuera de su caja"));
        Assert.Equal(EstadoCondicionAmbiental.NoConforme, noConforme.Resultado);
        Assert.False((await readDb.BitacoraIntermodular.SingleAsync(b => b.ReferenciaId == noConforme.FolioVerificacion)).Acuse);

        await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new VerificarFotoproteccionCommand(
            Epinefrina, "LOT-NO-EXISTE", "Subalmacén Urgencias", null, true, null, "farm-uuid-1", null)));
    }

    [Fact]
    public async Task Resguardo_Cdu18_ControladosEnBovedaConCustodioYRedFriaEnRefrigerador()
    {
        await using var provider = await CrearContenedorAsync($"Rsg_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var sinCustodio = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new AsignarResguardoCommand(
            Morfina, "LOT-MOR-2026A", Central, "Bóveda B-02", "BOVEDA", "resp-san-01", null)));
        Assert.Equal("SIN_CUSTODIA_ACTIVA", sinCustodio.Code);

        var enAnaquel = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new AsignarResguardoCommand(
            Morfina, "LOT-MOR-2026A", Central, "Anaquel A-09", "ANAQUEL", "resp-san-01", null)));
        Assert.Equal("CONTROLADO_REQUIERE_BOVEDA", enAnaquel.Code);

        var custodia = await sender.Send(new AsignarCustodiaCommand(Central, "resp-san-01", "Responsable Sanitario", null));
        Assert.False(custodia.EsRepetida);
        Assert.Null(custodia.ResponsableAnterior);

        var resguardo = await sender.Send(new AsignarResguardoCommand(
            "010.000.2102.00", "LOT-MOR-2026A", Central, "Bóveda B-02", "boveda", "resp-san-01", "Traslado a bóveda nueva"));
        Assert.StartsWith("FAR-RSG-", resguardo.FolioResguardo);
        Assert.Equal("Bóveda Controlados B-01", resguardo.UbicacionAnterior);
        Assert.Equal("Bóveda B-02", resguardo.UbicacionFisica);
        Assert.Equal("resp-san-01", resguardo.Custodio);
        Assert.Equal("Bóveda B-02", (await readDb.Existencias.SingleAsync(e => e.Lote!.NumeroLote == "LOT-MOR-2026A")).UbicacionFisica);

        // Cambio de custodio: se cierra el anterior y queda el historial
        var cambio = await sender.Send(new AsignarCustodiaCommand(Central, "resp-san-02", "Responsable Sanitario Suplente", null));
        Assert.Equal("resp-san-01", cambio.ResponsableAnterior);
        Assert.True((await sender.Send(new AsignarCustodiaCommand(Central, "resp-san-02", "Responsable Sanitario Suplente", null))).EsRepetida);

        var historial = await sender.Send(new ConsultarCustodiasQuery(Central));
        Assert.Equal(2, historial.Count);
        Assert.True(historial[0].Activa);
        Assert.Equal("resp-san-02", historial[0].Responsable);
        Assert.False(historial[1].Activa);
        Assert.NotNull(historial[1].FechaFin);

        Assert.Equal(3, await readDb.BitacoraIntermodular.CountAsync(b =>
            b.TipoOperacion == TipoOperacionBitacora.AuditoriaResguardo && b.ModuloDestino == "SEG"));

        // Red fría solo en refrigerador
        var albuminaEnAnaquel = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new AsignarResguardoCommand(
            Albumina, "LOT-ALB-2026A", Central, "Anaquel C-01", "ANAQUEL", "sup-uuid-01", null)));
        Assert.Equal("RED_FRIA_REQUIERE_REFRIGERADOR", albuminaEnAnaquel.Code);
        Assert.Equal(TipoResguardo.Refrigerador, (await sender.Send(new AsignarResguardoCommand(
            Albumina, "LOT-ALB-2026A", Central, "Red Fría RF-03", "REFRIGERADOR", "sup-uuid-01", null))).TipoResguardo);

        var sinExistencia = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new AsignarResguardoCommand(
            "010000010400", "LOT-PAR-2026A", "Subalmacén Urgencias", "Anaquel U-01", "ANAQUEL", "sup-uuid-01", null)));
        Assert.Equal("EXISTENCIA_NO_ENCONTRADA", sinExistencia.Code);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new AsignarResguardoCommand(
            Albumina, "LOT-ALB-2026A", Central, "Caja fuerte", "CAJA", "sup-uuid-01", null)));
    }

    [Fact]
    public async Task EndpointsCondicionesYResguardo_RespetanRolesYFormatoContrato()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiAmb_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

        var client = factory.CreateClient();
        var servicio = await ObtenerTokenAsync(client, RolesFarmacia.Servicio);
        var auxiliar = await ObtenerTokenAsync(client, RolesFarmacia.Auxiliar);
        var supervisor = await ObtenerTokenAsync(client, RolesFarmacia.Supervisor);
        var responsable = await ObtenerTokenAsync(client, RolesFarmacia.ResponsableSanitario);

        var lectura = await EnviarAsync(client, HttpMethod.Post, "/api/condiciones-ambientales/lecturas", servicio,
            Envolver("lecturaAmbiental", new { almacen = Central, origenSensor = "AMB-01", temperatura = 26.1m, humedad = 50m }));
        Assert.Equal(HttpStatusCode.Created, lectura.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await lectura.Content.ReadAsStreamAsync()))
        {
            var attrs = json.RootElement.GetProperty("data").GetProperty("attributes");
            Assert.Equal("DESVIACION", attrs.GetProperty("estado").GetString());
            Assert.Equal("TEMPERATURA_FUERA_NORMA", attrs.GetProperty("alertas")[0].GetString());
        }

        var historial = await EnviarAsync(client, HttpMethod.Get, "/api/condiciones-ambientales/lecturas?soloAlertas=true", auxiliar);
        Assert.Equal(HttpStatusCode.OK, historial.StatusCode);

        var foto = Envolver("verificacionFotoproteccion", new
        {
            claveMedicamento = Epinefrina, numeroLote = "LOT-EPI-2026A", almacen = "Subalmacén Urgencias",
            proteccionLuminica = true, personalUuid = "aux-uuid-1"
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Post, "/api/condiciones-ambientales/fotoproteccion", servicio, foto)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(client, HttpMethod.Post, "/api/condiciones-ambientales/fotoproteccion", auxiliar, foto)).StatusCode);

        var custodia = Envolver("custodia", new { almacen = Central, personalUuid = "resp-san-01", cargo = "Responsable Sanitario" });
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Post, "/api/custodias", supervisor, custodia)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(client, HttpMethod.Post, "/api/custodias", responsable, custodia)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Post, "/api/custodias", responsable, custodia)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Get, $"/api/custodias?almacen={Uri.EscapeDataString(Central)}", supervisor)).StatusCode);

        var resguardo = Envolver("resguardo", new
        {
            claveMedicamento = Morfina, numeroLote = "LOT-MOR-2026A", almacen = Central,
            ubicacionFisica = "Bóveda B-02", tipoResguardo = "BOVEDA", personalUuid = "sup-uuid-01"
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Post, "/api/resguardos", auxiliar, resguardo)).StatusCode);
        var asignado = await EnviarAsync(client, HttpMethod.Post, "/api/resguardos", supervisor, resguardo);
        Assert.Equal(HttpStatusCode.Created, asignado.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await asignado.Content.ReadAsStreamAsync()))
        {
            Assert.Equal("resp-san-01", json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("custodio").GetString());
        }
    }

    private static object Envolver(string type, object attributes) => new { data = new { type, attributes } };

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

    private static async Task<HttpResponseMessage> EnviarAsync(
        HttpClient client,
        HttpMethod metodo,
        string url,
        string token,
        object? cuerpo = null)
    {
        using var req = new HttpRequestMessage(metodo, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null)
        {
            req.Content = JsonContent.Create(cuerpo);
        }

        return await client.SendAsync(req);
    }
}
