using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.ReaccionesAdversas;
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

public sealed class ReaccionesAdversasTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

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

    private static RegistrarReaccionAdversaCommand CrearSram(
        string folioReferencia,
        string? numeroLote = "LOT-PAR-2026A",
        string gravedad = "MODERADA",
        string claveMedicamento = "010.000.0104.00") =>
        new(
            ModuloOrigen: "HOS",
            FolioReferencia: folioReferencia,
            PacienteUuid: "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d",
            PersonalUuid: "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e",
            ClaveMedicamento: claveMedicamento,
            NumeroLote: numeroLote,
            Gravedad: gravedad,
            DescripcionClinica: "Exantema pruriginoso tras administración",
            FechaIncidente: DateTime.Now.AddHours(-1),
            Desenlace: "EN_RECUPERACION");

    [Fact]
    public async Task RegistrarSram_Far11_CreaFolioEnEvaluacionEsIdempotenteYPublicaEventos()
    {
        await using var provider = await CrearContenedorAsync($"SramAlta_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var alta = await sender.Send(CrearSram("HOS-2026-000599", gravedad: "MORTAL"));
        Assert.False(alta.EsRepetida);
        Assert.StartsWith("FAR-SRAM-", alta.FolioSram);
        Assert.True(alta.FolioSram.Length <= 30);
        Assert.Equal(EstadoReaccionAdversa.EnEvaluacion, alta.Estado);

        // Pedido repetido (mismo moduloOrigen + folioReferencia): mismo folio, sin duplicar
        var repetida = await sender.Send(CrearSram("HOS-2026-000599", gravedad: "MORTAL"));
        Assert.True(repetida.EsRepetida);
        Assert.Equal(alta.FolioSram, repetida.FolioSram);

        var registro = await readDb.ReaccionesAdversas.SingleAsync();
        Assert.Equal(GravedadReaccionAdversa.SeriaBd, registro.Gravedad); // MORTAL del contrato -> SERIA en BD
        Assert.Equal(EstadoReaccionAdversa.Sospecha, registro.Estado);
        Assert.NotNull(registro.LoteId);
        Assert.Equal("EN_RECUPERACION", registro.Desenlace);

        var eventos = await readDb.BitacoraIntermodular.Where(b => b.ReferenciaId == alta.FolioSram).ToListAsync();
        Assert.Equal(2, eventos.Count);
        Assert.Contains(eventos, e => e.TipoOperacion == TipoOperacionBitacora.SramRegistrada);
        Assert.Contains(eventos, e => e.ModuloDestino == "EXP" && !e.Acuse);

        // FAR-12: regresa los valores del contrato, no los de la BD
        var consulta = await sender.Send(new ConsultarReaccionAdversaQuery(alta.FolioSram));
        Assert.Equal(alta.FolioSram, consulta.FolioSram);
        Assert.Equal("010000010400", consulta.ClaveMedicamento);
        Assert.Equal("LOT-PAR-2026A", consulta.NumeroLote);
        Assert.Equal(GravedadReaccionAdversa.Mortal, consulta.Gravedad);
        Assert.Equal(EstadoReaccionAdversa.EnEvaluacion, consulta.Estado);
        Assert.Null(consulta.Causalidad);
    }

    [Fact]
    public async Task EvaluarSram_ConLoteExterno_ConfirmaConCausalidadYNoAdmiteSegundaEvaluacion()
    {
        await using var provider = await CrearContenedorAsync($"SramEval_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        // Lote que no existe en el inventario de Farmacia: se conserva tal como lo reportó el módulo
        var alta = await sender.Send(CrearSram("URG-2026-000777", numeroLote: "LOT-EXTERNO-99"));
        var antes = await sender.Send(new ConsultarReaccionAdversaQuery(alta.FolioSram));
        Assert.Equal("LOT-EXTERNO-99", antes.NumeroLote);
        Assert.Null((await readDb.ReaccionesAdversas.SingleAsync()).LoteId);

        var evaluacion = await sender.Send(new EvaluarReaccionAdversaCommand(
            alta.FolioSram, "confirmada", "probable", "farm-uuid-01", "Relación temporal clara"));
        Assert.False(evaluacion.EsRepetida);
        Assert.Equal(EstadoReaccionAdversa.Confirmada, evaluacion.Estado);
        Assert.Equal(CausalidadReaccionAdversa.Probable, evaluacion.Causalidad);

        var despues = await sender.Send(new ConsultarReaccionAdversaQuery(alta.FolioSram));
        Assert.Equal(EstadoReaccionAdversa.Confirmada, despues.Estado);
        Assert.Equal(CausalidadReaccionAdversa.Probable, despues.Causalidad);

        var registro = await readDb.ReaccionesAdversas.SingleAsync();
        Assert.Equal("farm-uuid-01", registro.ConfirmadoPor);
        Assert.NotNull(registro.FechaConfirmacion);

        // Evaluación repetida idéntica: idempotente
        var repetida = await sender.Send(new EvaluarReaccionAdversaCommand(
            alta.FolioSram, "CONFIRMADA", "PROBABLE", "farm-uuid-01", null));
        Assert.True(repetida.EsRepetida);

        // Evaluación distinta sobre una SRAM cerrada: 409
        var conflicto = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(
            new EvaluarReaccionAdversaCommand(alta.FolioSram, "DESCARTADA", "IMPROBABLE", "farm-uuid-02", null)));
        Assert.Equal("SRAM_YA_EVALUADA", conflicto.Code);
        Assert.Equal(409, conflicto.StatusCode);

        var eventosExp = await readDb.BitacoraIntermodular
            .CountAsync(b => b.ReferenciaId == alta.FolioSram && b.ModuloDestino == "EXP");
        Assert.Equal(2, eventosExp); // vínculo al registrar + registro oficial al confirmar
    }

    [Fact]
    public async Task Sram_DatosInvalidosOFoliosInexistentes_LanzanErroresDelContrato()
    {
        await using var provider = await CrearContenedorAsync($"SramErr_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(CrearSram("HOS-ERR-1", gravedad: "CATASTROFICA")));

        var futura = CrearSram("HOS-ERR-2") with { FechaIncidente = DateTime.Now.AddDays(2) };
        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(futura));

        var sinMedicamento = await Assert.ThrowsAsync<NotFoundException>(() =>
            sender.Send(CrearSram("HOS-ERR-3", claveMedicamento: "999999999999")));
        Assert.Equal("MEDICAMENTO_NO_ENCONTRADO", sinMedicamento.Code);

        var sinFolio = await Assert.ThrowsAsync<NotFoundException>(() =>
            sender.Send(new ConsultarReaccionAdversaQuery("FAR-SRAM-000000-NOEXISTE")));
        Assert.Equal("SRAM_NO_ENCONTRADA", sinFolio.Code);

        var alta = await sender.Send(CrearSram("HOS-ERR-4"));
        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(
            new EvaluarReaccionAdversaCommand(alta.FolioSram, "CONFIRMADA", null, "farm-uuid-01", null)));
    }

    [Fact]
    public async Task EndpointsSram_Far11Far12_CumplenContratoHttpYRoles()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiSram_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado"
                });
            });
        });

        var client = factory.CreateClient();
        var tokenServicio = await ObtenerTokenAsync(client, "piso", RolesFarmacia.Servicio);
        var tokenAuxiliar = await ObtenerTokenAsync(client, "farmacia", RolesFarmacia.Auxiliar);
        var tokenFarmaceutico = await ObtenerTokenAsync(client, "farmacia", RolesFarmacia.Farmaceutico);

        var body = new
        {
            data = new
            {
                type = "reaccionAdversa",
                attributes = new
                {
                    moduloOrigen = "HOS",
                    folioReferencia = "HOS-2026-000599",
                    pacienteUuid = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d",
                    personalUuid = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e",
                    claveMedicamento = "010.000.0104.00",
                    numeroLote = "LOT-PAR-2026A",
                    gravedad = "MODERADA",
                    descripcionClinica = "Exantema pruriginoso tras administración",
                    fechaIncidente = DateTime.Now.AddHours(-2).ToString("yyyy-MM-ddTHH:mm:ss")
                }
            }
        };

        // Rol de Farmacia sin permiso para SRAM: 403 con formato errors[]
        var prohibido = await EnviarAsync(client, HttpMethod.Post, "/api/reacciones-adversas", tokenAuxiliar, body);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);
        Assert.Equal("ROL_SIN_PERMISO", await LeerCodigoErrorAsync(prohibido));

        // FAR-11: 201 la primera vez y 200 con el mismo folio si se repite
        var creada = await EnviarAsync(client, HttpMethod.Post, "/api/reacciones-adversas", tokenServicio, body);
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        using var creadaJson = await JsonDocument.ParseAsync(await creada.Content.ReadAsStreamAsync());
        Assert.Equal("reaccionAdversa", creadaJson.RootElement.GetProperty("data").GetProperty("type").GetString());
        var attrsAlta = creadaJson.RootElement.GetProperty("data").GetProperty("attributes");
        var folioSram = attrsAlta.GetProperty("folioSram").GetString()!;
        Assert.Equal("EN_EVALUACION", attrsAlta.GetProperty("estado").GetString());

        var repetida = await EnviarAsync(client, HttpMethod.Post, "/api/reacciones-adversas", tokenServicio, body);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        using var repetidaJson = await JsonDocument.ParseAsync(await repetida.Content.ReadAsStreamAsync());
        Assert.Equal(folioSram, repetidaJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioSram").GetString());

        // FAR-12: exactamente los campos del contrato, sin IDs de BD
        var consulta = await EnviarAsync(client, HttpMethod.Get, $"/api/reacciones-adversas/{folioSram}", tokenServicio);
        Assert.Equal(HttpStatusCode.OK, consulta.StatusCode);
        using var consultaJson = await JsonDocument.ParseAsync(await consulta.Content.ReadAsStreamAsync());
        var attrs = consultaJson.RootElement.GetProperty("data").GetProperty("attributes");
        var campos = attrs.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(
            new[] { "causalidad", "claveMedicamento", "estado", "folioSram", "gravedad", "numeroLote", "pacienteUuid" },
            campos);
        Assert.Equal(JsonValueKind.Null, attrs.GetProperty("causalidad").ValueKind);
        Assert.Equal("MODERADA", attrs.GetProperty("gravedad").GetString());

        // Evaluación interna: solo FAR_FARMACEUTICO
        var evaluacionBody = new { data = new { type = "reaccionAdversa", attributes = new { estado = "CONFIRMADA", causalidad = "PROBABLE" } } };
        var evaluacionServicio = await EnviarAsync(client, HttpMethod.Put, $"/api/reacciones-adversas/{folioSram}/evaluacion", tokenServicio, evaluacionBody);
        Assert.Equal(HttpStatusCode.Forbidden, evaluacionServicio.StatusCode);

        var evaluacion = await EnviarAsync(client, HttpMethod.Put, $"/api/reacciones-adversas/{folioSram}/evaluacion", tokenFarmaceutico, evaluacionBody);
        Assert.Equal(HttpStatusCode.OK, evaluacion.StatusCode);

        var confirmada = await EnviarAsync(client, HttpMethod.Get, $"/api/reacciones-adversas/{folioSram}", tokenServicio);
        using var confirmadaJson = await JsonDocument.ParseAsync(await confirmada.Content.ReadAsStreamAsync());
        var attrsConf = confirmadaJson.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("CONFIRMADA", attrsConf.GetProperty("estado").GetString());
        Assert.Equal("PROBABLE", attrsConf.GetProperty("causalidad").GetString());

        // Errores del contrato: 404 y 400
        var inexistente = await EnviarAsync(client, HttpMethod.Get, "/api/reacciones-adversas/FAR-SRAM-000000-NOEXISTE", tokenServicio);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal("SRAM_NO_ENCONTRADA", await LeerCodigoErrorAsync(inexistente));

        var invalida = new
        {
            data = new
            {
                type = "reaccionAdversa",
                attributes = new
                {
                    moduloOrigen = "HOS",
                    folioReferencia = "HOS-2026-000600",
                    pacienteUuid = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d",
                    claveMedicamento = "010.000.0104.00",
                    gravedad = "CATASTROFICA",
                    descripcionClinica = "Prueba"
                }
            }
        };
        var datosInvalidos = await EnviarAsync(client, HttpMethod.Post, "/api/reacciones-adversas", tokenServicio, invalida);
        Assert.Equal(HttpStatusCode.BadRequest, datosInvalidos.StatusCode);
        Assert.Equal("DATOS_INVALIDOS", await LeerCodigoErrorAsync(datosInvalidos));
    }

    private static async Task<string> ObtenerTokenAsync(HttpClient client, string clientId, string rol)
    {
        var resp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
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

    private static async Task<string?> LeerCodigoErrorAsync(HttpResponseMessage resp)
    {
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        return doc.RootElement.GetProperty("errors")[0].GetProperty("code").GetString();
    }
}
