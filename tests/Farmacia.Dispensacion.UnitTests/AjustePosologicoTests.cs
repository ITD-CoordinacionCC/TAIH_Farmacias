using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Farmacia.Dispensacion.Infrastructure.Security;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class AjustePosologicoTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";
    private const string Metformina = "010000104200";
    private const string Paracetamol = "010000010400";

    private static async Task<ServiceProvider> CrearContenedorAsync(string dbName, IExpedienteClient? expediente = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = dbName,
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado",
                ["Modulos:Expediente:Modo"] = "Simulado"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config, dbName);
        if (expediente is not null)
        {
            services.AddSingleton(expediente);
        }

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await DatabaseSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<IWriteDbContext>());
        return provider;
    }

    private static async Task<string> CrearRecetaAsync(ISender sender, string paciente, string clave, string dosis, int frecuenciaHoras)
    {
        var receta = await sender.Send(new RecibirRecetaCommand(
            "CE", $"CE-AJP-{Guid.NewGuid():N}"[..20], paciente, "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e", "7654321", "TS-AJP-01", null,
            "ORDINARIA", null, true, DateTime.Now,
            [new PartidaRecetaItem(clave, dosis, "ORAL", frecuenciaHoras, 5, 10)]));
        return receta.FolioReceta;
    }

    [Fact]
    public async Task EvaluarAjuste_Cdu12_SugiereSegunFuncionRenalYHepatica()
    {
        await using var provider = await CrearContenedorAsync($"Ajp_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        // Metformina 850 mg cada 12 h = 1700 mg/día con TFG 35: reducir a máximo 1 g/día
        var metformina = await CrearRecetaAsync(sender, "pac-ajp-1", Metformina, "850 mg", 12);
        var renal = await sender.Send(new EvaluarAjustePosologicoCommand(
            metformina, new LaboratoriosItem(35m, null, null, null, null, null), "farm-uuid-1"));
        Assert.Equal(EstadoAjustePosologico.PendienteDecision, renal.Estado);
        Assert.StartsWith("FAR-AJP-", renal.FolioAjuste);
        Assert.Equal(OrigenLaboratorios.Peticion, renal.OrigenLaboratorios);
        Assert.Equal(FuncionOrganica.DisfuncionModerada, renal.FuncionRenal);
        Assert.Equal(FuncionOrganica.SinDatos, renal.FuncionHepatica);
        var sugerencia = Assert.Single(renal.Sugerencias);
        Assert.Equal(TipoAjustePosologico.Renal, sugerencia.Tipo);
        Assert.Equal(1700m, sugerencia.DosisActualDiariaMg);
        Assert.Equal(1000m, sugerencia.DosisSugeridaDiariaMg);
        Assert.False(sugerencia.Contraindicado);

        var marca = $"[FOLIO:{renal.FolioAjuste}]";
        var evaluacion = await readDb.EvaluacionesClinicas.SingleAsync(e => e.Observaciones!.Contains(marca));
        Assert.Equal(ResultadoEvaluacionClinica.Pendiente, evaluacion.Resultado);
        Assert.False(evaluacion.DosisValidada);

        // TFG 20: contraindicada
        var grave = await sender.Send(new EvaluarAjustePosologicoCommand(
            metformina, new LaboratoriosItem(20m, null, null, null, null, null), null));
        Assert.True(Assert.Single(grave.Sugerencias).Contraindicado);
        Assert.Equal(FuncionOrganica.DisfuncionGrave, grave.FuncionRenal);

        // Solo creatinina: TFG estimada por rangos (creatinina 3.2 equivale a menos de 30)
        var creatinina = await sender.Send(new EvaluarAjustePosologicoCommand(
            metformina, new LaboratoriosItem(null, 3.2m, null, null, null, null), null));
        Assert.True(Assert.Single(creatinina.Sugerencias).Contraindicado);

        // Paracetamol 1 g cada 6 h = 4 g/día con Child-Pugh B: máximo 2 g/día; con Child-Pugh C, evitarlo
        var paracetamol = await CrearRecetaAsync(sender, "pac-ajp-2", Paracetamol, "1000 mg", 6);
        var hepatica = await sender.Send(new EvaluarAjustePosologicoCommand(
            paracetamol, new LaboratoriosItem(90m, null, 150m, 130m, 1.5m, "B"), null));
        Assert.Equal(FuncionOrganica.DisfuncionModerada, hepatica.FuncionHepatica);
        Assert.Equal(FuncionOrganica.Normal, hepatica.FuncionRenal);
        var limite = Assert.Single(hepatica.Sugerencias);
        Assert.Equal(TipoAjustePosologico.Hepatico, limite.Tipo);
        Assert.Equal(2000m, limite.DosisSugeridaDiariaMg);
        Assert.True(Assert.Single((await sender.Send(new EvaluarAjustePosologicoCommand(
            paracetamol, new LaboratoriosItem(90m, null, null, null, null, "C"), null))).Sugerencias).Contraindicado);

        // Dosis que ya cabe en el máximo ajustado (500 mg cada 12 h = 1 g/día) y función normal: sin ajuste
        var dentro = await CrearRecetaAsync(sender, "pac-ajp-3", Metformina, "500 mg", 12);
        var sinAjuste = await sender.Send(new EvaluarAjustePosologicoCommand(
            dentro, new LaboratoriosItem(40m, null, null, null, null, null), null));
        Assert.Equal(EstadoAjustePosologico.SinAjuste, sinAjuste.Estado);
        Assert.Null(sinAjuste.FolioAjuste);
        Assert.Equal(EstadoAjustePosologico.SinAjuste, (await sender.Send(new EvaluarAjustePosologicoCommand(
            dentro, new LaboratoriosItem(95m, 0.9m, 25m, 22m, 0.8m, null), null))).Estado);

        // Sin laboratorios en la petición: Expediente simulado con valores normales
        var simulado = await sender.Send(new EvaluarAjustePosologicoCommand(metformina, null, null));
        Assert.Equal(OrigenLaboratorios.Simulado, simulado.OrigenLaboratorios);
        Assert.Equal(EstadoAjustePosologico.SinAjuste, simulado.Estado);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new EvaluarAjustePosologicoCommand(
            metformina, new LaboratoriosItem(null, null, null, null, null, "D"), null)));
        var sinReceta = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new EvaluarAjustePosologicoCommand("FAR-REC-NOEXISTE", null, null)));
        Assert.Equal("RECETA_NO_ENCONTRADA", sinReceta.Code);
    }

    [Fact]
    public async Task EvaluarAjuste_ConExpediente_UsaSusLaboratoriosOMarcaSinDatos()
    {
        var expediente = new ExpedienteFalso();
        await using var provider = await CrearContenedorAsync($"AjpExp_{Guid.NewGuid():N}", expediente);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var receta = await CrearRecetaAsync(sender, "pac-ajp-exp", Metformina, "850 mg", 12);

        expediente.Respuesta = new LaboratoriosPacienteResult(true, true, false, 70, 60m, 25m, 2.8m, null, null, null, null, "2026-12-09");
        var conDatos = await sender.Send(new EvaluarAjustePosologicoCommand(receta, null, null));
        Assert.Equal(OrigenLaboratorios.Expediente, conDatos.OrigenLaboratorios);
        Assert.True(Assert.Single(conDatos.Sugerencias).Contraindicado);
        Assert.Equal("pac-ajp-exp", expediente.UltimoPaciente);

        expediente.Respuesta = new LaboratoriosPacienteResult(false, false, false, null, null, null, null, null, null, null, null, null);
        var caido = await sender.Send(new EvaluarAjustePosologicoCommand(receta, null, null));
        Assert.Equal(EstadoAjustePosologico.SinDatos, caido.Estado);
        Assert.Equal(OrigenLaboratorios.NoDisponible, caido.OrigenLaboratorios);
        Assert.Empty(caido.Sugerencias);

        // Expediente conoce al paciente (edad y peso) pero no tiene laboratorios: no se puede dar por buena la dosis
        expediente.Respuesta = new LaboratoriosPacienteResult(true, true, false, 70, 60m, null, null, null, null, null, null, null);
        var sinLaboratorios = await sender.Send(new EvaluarAjustePosologicoCommand(receta, null, null));
        Assert.Equal(EstadoAjustePosologico.SinDatos, sinLaboratorios.Estado);
        Assert.Equal(OrigenLaboratorios.Expediente, sinLaboratorios.OrigenLaboratorios);

        var peticionVacia = await sender.Send(new EvaluarAjustePosologicoCommand(
            receta, new LaboratoriosItem(null, null, null, null, null, null), null));
        Assert.Equal(EstadoAjustePosologico.SinDatos, peticionVacia.Estado);
    }

    [Fact]
    public async Task DecidirAjuste_Cdu12_RegistraAceptacionORechazo()
    {
        await using var provider = await CrearContenedorAsync($"AjpDec_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var receta = await CrearRecetaAsync(sender, "pac-ajp-dec", Metformina, "850 mg", 12);
        var primera = await sender.Send(new EvaluarAjustePosologicoCommand(receta, new LaboratoriosItem(35m, null, null, null, null, null), null));
        var segunda = await sender.Send(new EvaluarAjustePosologicoCommand(receta, new LaboratoriosItem(20m, null, null, null, null, null), null));

        var aceptada = await sender.Send(new DecidirAjustePosologicoCommand(primera.FolioAjuste!, "aceptada", "farm-uuid-1", null));
        Assert.Equal(EstadoAjustePosologico.Aceptado, aceptada.Estado);
        Assert.Equal("farm-uuid-1", aceptada.DecididoPor);

        var evalAceptada = await readDb.EvaluacionesClinicas.SingleAsync(e => e.Observaciones!.Contains($"[FOLIO:{primera.FolioAjuste}]"));
        Assert.Equal(ResultadoEvaluacionClinica.Aprobada, evalAceptada.Resultado);
        Assert.True(evalAceptada.DosisValidada);
        Assert.Equal("farm-uuid-1", evalAceptada.EvaluadoPor);
        Assert.True((await readDb.BitacoraIntermodular.SingleAsync(b => b.ReferenciaId == primera.FolioAjuste)).Acuse);

        Assert.True((await sender.Send(new DecidirAjustePosologicoCommand(primera.FolioAjuste!, "ACEPTADA", "farm-uuid-1", null))).EsRepetida);
        var conflicto = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            sender.Send(new DecidirAjustePosologicoCommand(primera.FolioAjuste!, "RECHAZADA", "farm-uuid-2", "Cambio de criterio")));
        Assert.Equal("AJUSTE_YA_DECIDIDO", conflicto.Code);

        // Rechazar exige motivo
        await Assert.ThrowsAsync<ValidationException>(() =>
            sender.Send(new DecidirAjustePosologicoCommand(segunda.FolioAjuste!, "RECHAZADA", "farm-uuid-1", null)));
        var rechazada = await sender.Send(new DecidirAjustePosologicoCommand(
            segunda.FolioAjuste!, "RECHAZADA", "farm-uuid-1", "Nefrología indica mantener dosis con vigilancia"));
        Assert.Equal(EstadoAjustePosologico.Rechazado, rechazada.Estado);
        Assert.Equal(ResultadoEvaluacionClinica.Rechazada,
            (await readDb.EvaluacionesClinicas.SingleAsync(e => e.Observaciones!.Contains($"[FOLIO:{segunda.FolioAjuste}]"))).Resultado);

        var consulta = await sender.Send(new ConsultarAjustePosologicoQuery(segunda.FolioAjuste!));
        Assert.Equal(DecisionAjustePosologico.Rechazada, consulta.Decision);
        Assert.Equal("Nefrología indica mantener dosis con vigilancia", consulta.MotivoDecision);

        var noExiste = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new ConsultarAjustePosologicoQuery("FAR-AJP-NOEXISTE")));
        Assert.Equal("AJUSTE_NO_ENCONTRADO", noExiste.Code);
    }

    [Fact]
    public async Task ExpedienteClient_ModoHttp_LeeLaboratoriosYManejaErrores()
    {
        const string paciente = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";
        var handler = new ColaHandler(
            (HttpStatusCode.OK, """
                { "data": { "type": "laboratoriosPaciente", "attributes": {
                    "pacienteUuid": "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d", "edad": 72, "pesoKg": 61.5,
                    "laboratorios": { "tfg": 38, "creatinina": 1.9, "tgp": 30, "tgo": 28, "bilirrubinaTotal": 0.9, "fechaMuestra": "2026-12-09" } } } }
                """),
            (HttpStatusCode.NotFound, null),
            (HttpStatusCode.InternalServerError, null));

        var cliente = new ExpedienteClient(
            new HttpClient(handler),
            Options.Create(new ModulosOptions
            {
                Expediente = new ModuloEndpointOptions
                {
                    UrlBase = "http://localhost:5104",
                    Modo = "Http",
                    RutaConsulta = "/api/pacientes/{pacienteUuid}/laboratorios"
                }
            }),
            new JwtTokenService(Options.Create(new JwtOptions { Llave = LlaveJwtPruebas })),
            NullLogger<ExpedienteClient>.Instance);

        var datos = await cliente.ObtenerLaboratoriosAsync(paciente);
        Assert.Equal($"http://localhost:5104/api/pacientes/{paciente}/laboratorios", handler.Urls[0]);
        Assert.True(datos.Encontrado);
        Assert.False(datos.Simulado);
        Assert.Equal(72, datos.Edad);
        Assert.Equal(38m, datos.Tfg);
        Assert.Equal(1.9m, datos.CreatininaSerica);
        Assert.Equal(30m, datos.Alt);
        Assert.Equal("2026-12-09", datos.FechaMuestra);

        var noEncontrado = await cliente.ObtenerLaboratoriosAsync(paciente);
        Assert.True(noEncontrado.ModuloDisponible);
        Assert.False(noEncontrado.Encontrado);

        Assert.False((await cliente.ObtenerLaboratoriosAsync(paciente)).ModuloDisponible);
        Assert.False((await cliente.ObtenerLaboratoriosAsync(paciente)).ModuloDisponible); // sin conexión
    }

    [Fact]
    public async Task ExpedienteClient_LeeElResumenClinicoDeExpedienteSinInventarLaboratorios()
    {
        const string paciente = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";
        var handler = new ColaHandler((HttpStatusCode.OK, """
            { "data": { "type": "resumenClinico", "attributes": {
                "pacienteUuid": "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d", "edadAnios": 68, "edadAproximada": false,
                "sexo": "F", "pesoKg": 58.5, "tallaCm": 160, "alergias": [], "ultimaAtencion": { "fecha": "2026-12-01" } } } }
            """));

        var cliente = new ExpedienteClient(
            new HttpClient(handler),
            Options.Create(new ModulosOptions { Expediente = new ModuloEndpointOptions { UrlBase = "http://localhost:5104", Modo = "Http" } }),
            new JwtTokenService(Options.Create(new JwtOptions { Llave = LlaveJwtPruebas })),
            NullLogger<ExpedienteClient>.Instance);

        var datos = await cliente.ObtenerLaboratoriosAsync(paciente);

        Assert.Equal($"http://localhost:5104/api/pacientes/{paciente}/resumen-clinico", handler.Urls[0]);
        Assert.Equal(68, datos.Edad);
        Assert.Equal(58.5m, datos.PesoKg);
        Assert.Null(datos.Tfg);
        Assert.Null(datos.CreatininaSerica);
        Assert.Null(datos.FechaMuestra);
    }

    [Fact]
    public async Task EndpointsAjustePosologico_RespetanRolesYFormatoContrato()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiAjp_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Modulos:Expediente:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

        var client = factory.CreateClient();
        var servicio = await ObtenerTokenAsync(client, RolesFarmacia.Servicio);
        var farmaceutico = await ObtenerTokenAsync(client, RolesFarmacia.Farmaceutico);

        var receta = await EnviarAsync(client, HttpMethod.Post, "/api/recetas", servicio, new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-AJP-API-1",
                    pacienteUuid = "pac-ajp-api",
                    medicoPersonalUuid = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e",
                    cedulaMedico = "7654321",
                    cedulaTrabajoSocial = "TS-AJP-02",
                    tipoReceta = "ORDINARIA",
                    alergiasValidadasExpediente = true,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = new[] { new { claveMedicamento = Metformina, dosis = "850 mg", viaAdministracion = "ORAL", frecuenciaHoras = 12, duracionDias = 5, cantidadSolicitada = 10 } }
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, receta.StatusCode);
        string folioReceta;
        using (var json = await JsonDocument.ParseAsync(await receta.Content.ReadAsStreamAsync()))
        {
            folioReceta = json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString()!;
        }

        object Evaluar(decimal? tfg) => new
        {
            data = new { type = "ajustePosologico", attributes = new { folioReceta, laboratorios = tfg is null ? null : new { tfg } } }
        };

        var sinAjuste = await EnviarAsync(client, HttpMethod.Post, "/api/validacion-clinica/ajuste-posologico", farmaceutico, Evaluar(null));
        Assert.Equal(HttpStatusCode.OK, sinAjuste.StatusCode);

        var conAjuste = await EnviarAsync(client, HttpMethod.Post, "/api/validacion-clinica/ajuste-posologico", servicio, Evaluar(35m));
        Assert.Equal(HttpStatusCode.Created, conAjuste.StatusCode);
        string folio;
        using (var json = await JsonDocument.ParseAsync(await conAjuste.Content.ReadAsStreamAsync()))
        {
            var attrs = json.RootElement.GetProperty("data").GetProperty("attributes");
            folio = attrs.GetProperty("folioAjuste").GetString()!;
            Assert.Equal("PENDIENTE_DECISION", attrs.GetProperty("estado").GetString());
            Assert.Equal(JsonValueKind.Null, attrs.GetProperty("decision").ValueKind);
            Assert.False(attrs.TryGetProperty("esRepetida", out _));
        }

        var decision = new { data = new { type = "ajustePosologico", attributes = new { decision = "ACEPTADA", personalUuid = "farm-uuid-1" } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Put, $"/api/validacion-clinica/ajuste-posologico/{folio}/decision", servicio, decision)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Put, $"/api/validacion-clinica/ajuste-posologico/{folio}/decision", farmaceutico, decision)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Get, $"/api/validacion-clinica/ajuste-posologico/{folio}", servicio)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(client, HttpMethod.Get, "/api/validacion-clinica/ajuste-posologico/FAR-AJP-NOEXISTE", servicio)).StatusCode);
    }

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

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient client, HttpMethod metodo, string url, string token, object? cuerpo = null)
    {
        using var req = new HttpRequestMessage(metodo, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null)
        {
            req.Content = JsonContent.Create(cuerpo);
        }

        return await client.SendAsync(req);
    }

    private sealed class ExpedienteFalso : IExpedienteClient
    {
        public LaboratoriosPacienteResult Respuesta { get; set; } =
            new(true, true, false, null, null, null, null, null, null, null, null, null);

        public string? UltimoPaciente { get; private set; }

        public Task<LaboratoriosPacienteResult> ObtenerLaboratoriosAsync(string pacienteUuid, CancellationToken cancellationToken = default)
        {
            UltimoPaciente = pacienteUuid;
            return Task.FromResult(Respuesta);
        }
    }

    /// <summary>Responde en orden; sin respuestas pendientes simula falta de conexión.</summary>
    private sealed class ColaHandler(params (HttpStatusCode Status, string? Json)[] respuestas) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string? Json)> _respuestas = new(respuestas);

        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.ToString());
            if (!_respuestas.TryDequeue(out var r))
            {
                throw new HttpRequestException("Sin conexión con Expediente (simulado en prueba).");
            }

            var msg = new HttpResponseMessage(r.Status);
            if (r.Json is not null)
            {
                msg.Content = new StringContent(r.Json, Encoding.UTF8, "application/json");
            }

            return Task.FromResult(msg);
        }
    }
}
