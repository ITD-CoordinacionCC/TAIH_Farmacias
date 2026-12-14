using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.BajasTecnicas;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.Requerimientos;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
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

public sealed class RequerimientosTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";
    private const string Epinefrina = "010000061100";
    private const string Insulina = "010000415000";
    private const string Albumina = "010000382000";

    private static async Task<ServiceProvider> CrearContenedorAsync(string dbName, IAlmacenClient? almacen = null)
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
        if (almacen is not null)
        {
            services.AddSingleton(almacen);
        }

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await DatabaseSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<IWriteDbContext>());
        return provider;
    }

    /// <summary>
    /// Deja una fuente de cada tipo: epinefrina bajo su mínimo, un vale de insulina sin surtir y una receta de CE
    /// con datos de prescriptor pero sin alergias validadas.
    /// </summary>
    private static async Task<string> PrepararFuentesAsync(IServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var epinefrina = await db.Existencias.SingleAsync(e => e.Lote!.Medicamento!.ClaveInstitucional == Epinefrina);
        epinefrina.CantidadMinima = 50; // 40 disponibles contra un mínimo de 50
        await db.SaveChangesAsync();

        var conVale = await sender.Send(new RecibirRecetaCommand(
            "CE", "CE-REQ-VALE-1", "pac-req-1", "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e", "7654321", "TS-REQ-01", null,
            "ORDINARIA", null, true, DateTime.Now,
            [new PartidaRecetaItem(Insulina, "10 UI", "SUBCUTANEA", 24, 10, 10)]));
        Assert.Equal(EstadoReceta.ParcialConVale, conVale.Estado);

        var sinDatos = await sender.Send(new RecibirRecetaCommand(
            "CE", "CE-REQ-DATOS-1", "pac-req-2", "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e", null, "TS-REQ-02", null,
            "ORDINARIA", null, false, DateTime.Now,
            [new PartidaRecetaItem("010000104200", "850 mg", "ORAL", 12, 5, 10)]));
        return sinDatos.FolioReceta;
    }

    [Fact]
    public async Task Consolidar_Cdu21_ReuneStockMinimoValesYDatosClinicosSinDuplicar()
    {
        await using var provider = await CrearContenedorAsync($"Req_{Guid.NewGuid():N}");
        var folioRecetaSinDatos = await PrepararFuentesAsync(provider);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var primera = await sender.Send(new ConsolidarRequerimientosCommand());
        Assert.Equal(1, primera.StockMinimo);
        Assert.Equal(1, primera.ValesPendientes);
        Assert.Equal(1, primera.DatosClinicos);
        Assert.All(primera.FoliosNuevos, f => Assert.StartsWith("FAR-REQ-", f));

        // Una segunda corrida no duplica lo que sigue abierto
        var segunda = await sender.Send(new ConsolidarRequerimientosCommand());
        Assert.Empty(segunda.FoliosNuevos);

        var todos = await sender.Send(new ConsultarRequerimientosQuery(null, null, null, null));
        Assert.Equal(3, todos.Count);
        var stock = Assert.Single(todos, r => r.Origen == OrigenRequerimiento.StockMinimo);
        Assert.Equal(EstadoRequerimiento.Enviado, stock.Estado);
        Assert.False(string.IsNullOrWhiteSpace(stock.FolioExterno));
        Assert.Equal("ALM", stock.ModuloDestino);
        Assert.Equal(Epinefrina, stock.ClaveMedicamento);
        Assert.Equal(60, stock.Cantidad); // max(2·50 − 40, 50)
        Assert.Equal(PrioridadRequerimiento.Alta, stock.Prioridad);

        var vale = Assert.Single(todos, r => r.Origen == OrigenRequerimiento.ValePendiente);
        Assert.Equal(EstadoRequerimiento.Enviado, vale.Estado);
        Assert.False(string.IsNullOrWhiteSpace(vale.FolioExterno));
        Assert.Equal(Insulina, vale.ClaveMedicamento);
        Assert.Equal(10, vale.Cantidad);

        var datos = Assert.Single(await sender.Send(new ConsultarRequerimientosQuery("consulta externa", null, null, null)));
        Assert.Equal(OrigenRequerimiento.DatosClinicos, datos.Origen);
        Assert.Equal("CE", datos.ModuloDestino);
        Assert.Equal(folioRecetaSinDatos, datos.Referencia);
        Assert.Equal(PrioridadRequerimiento.Alta, datos.Prioridad);
        Assert.Equal(EstadoRequerimiento.Pendiente, datos.Estado);
        Assert.DoesNotContain("médico prescriptor", datos.Motivo);
        Assert.Contains("alergias", datos.Motivo);
        Assert.Null(datos.ClaveMedicamento);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new ConsultarRequerimientosQuery("FARMACIA", null, null, null)));
    }

    [Fact]
    public async Task RequerimientosDeBajaTecnica_AparecenEnLaBitacoraIncluidosLosDelFormatoAnterior()
    {
        await using var provider = await CrearContenedorAsync($"ReqBaja_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();

        var baja = await sender.Send(new RegistrarBajaTecnicaCommand(
            Albumina, "LOT-ALB-2026A", "PERDIDA_CADENA_FRIO", 2, "sup-uuid-01", null, null));

        var requerimiento = await sender.Send(new ConsultarRequerimientoQuery(baja.FolioRequerimiento));
        Assert.Equal(OrigenRequerimiento.BajaTecnica, requerimiento.Origen);
        Assert.Equal(PrioridadRequerimiento.Urgente, requerimiento.Prioridad);
        Assert.Equal(baja.FolioBaja, requerimiento.Referencia);
        Assert.Equal(2, requerimiento.Cantidad);
        Assert.Single(requerimiento.Historial);

        // Registro guardado con el formato anterior (sin origen, estado ni historial)
        db.BitacoraIntermodular.Add(new BitacoraIntermodular
        {
            ModuloOrigen = "FAR",
            ModuloDestino = "ALM",
            TipoOperacion = TipoOperacionBitacora.RequerimientoReposicion,
            ReferenciaId = "FAR-REQ-LEGADO-1",
            Detalle = """{"folioRequerimiento":"FAR-REQ-LEGADO-1","folioBaja":"FAR-BAJ-X","claveMedicamento":"010000010400","cantidad":5,"prioridad":"NORMAL","motivo":"Reposición por baja técnica (CADUCIDAD)"}"""
        });
        await db.SaveChangesAsync();

        var legado = await sender.Send(new ConsultarRequerimientoQuery("FAR-REQ-LEGADO-1"));
        Assert.Equal(OrigenRequerimiento.BajaTecnica, legado.Origen);
        Assert.Equal(EstadoRequerimiento.Pendiente, legado.Estado);
        Assert.Equal("FAR-BAJ-X", legado.Referencia);
        Assert.Equal(2, (await sender.Send(new ConsultarRequerimientosQuery(null, null, null, "baja_tecnica"))).Count);
    }

    [Fact]
    public async Task EstadosYEnvioAlmacen_Cdu21_RespetanTransicionesYReintentan()
    {
        var almacen = new AlmacenFalso();
        await using var provider = await CrearContenedorAsync($"ReqEst_{Guid.NewGuid():N}", almacen);
        await PrepararFuentesAsync(provider);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        almacen.Respuestas.Enqueue(new ResurtidoAlmacenResult(null, "PENDIENTE", false)); // stock queda pendiente y se reintenta
        almacen.Respuestas.Enqueue(new ResurtidoAlmacenResult("SOL-VALE-AUTO", "RECIBIDA", true));
        await sender.Send(new ConsolidarRequerimientosCommand());
        var solicitudesPrevias = almacen.Solicitudes.Count; // la receta con vale ya pidió resurtido
        var todos = await sender.Send(new ConsultarRequerimientosQuery(null, null, null, null));
        var stock = todos.Single(r => r.Origen == OrigenRequerimiento.StockMinimo).FolioRequerimiento;
        var vale = todos.Single(r => r.Origen == OrigenRequerimiento.ValePendiente).FolioRequerimiento;
        var datos = todos.Single(r => r.Origen == OrigenRequerimiento.DatosClinicos).FolioRequerimiento;

        // Si Almacén falla también durante el reintento manual, conserva la bitácora; la segunda llamada lo envía.
        almacen.Respuestas.Enqueue(new ResurtidoAlmacenResult(null, "PENDIENTE", false));
        almacen.Respuestas.Enqueue(new ResurtidoAlmacenResult("SOL-REQ-1", "RECIBIDA", true));

        var caido = await sender.Send(new EnviarRequerimientoAlmacenCommand(stock, "aux-uuid-1"));
        Assert.Equal(EstadoRequerimiento.Pendiente, caido.Estado);
        Assert.Equal(3, caido.Historial.Count);

        var enviado = await sender.Send(new EnviarRequerimientoAlmacenCommand(stock, "aux-uuid-1"));
        Assert.Equal(EstadoRequerimiento.Enviado, enviado.Estado);
        Assert.Equal("SOL-REQ-1", enviado.FolioExterno);
        Assert.Equal(stock, almacen.Solicitudes[^1].Folio);
        Assert.Equal(Epinefrina, almacen.Solicitudes[^1].Clave);
        Assert.Equal(60, almacen.Solicitudes[^1].Cantidad);

        var repetido = await sender.Send(new EnviarRequerimientoAlmacenCommand(stock, "aux-uuid-1"));
        Assert.True(repetido.EsRepetida);
        Assert.Equal(solicitudesPrevias + 2, almacen.Solicitudes.Count);

        // Seguimiento hasta el cumplimiento
        Assert.Equal(EstadoRequerimiento.EnProceso, (await sender.Send(new ActualizarEstadoRequerimientoCommand(stock, "en_proceso", "aux-uuid-1", null))).Estado);
        var atendido = await sender.Send(new ActualizarEstadoRequerimientoCommand(stock, "ATENDIDO", "aux-uuid-1", "Recibido en recepción técnica"));
        Assert.Equal(6, atendido.Historial.Count);
        Assert.True((await readDb.BitacoraIntermodular.SingleAsync(b => b.ReferenciaId == stock)).Acuse);
        Assert.True((await sender.Send(new ActualizarEstadoRequerimientoCommand(stock, "ATENDIDO", null, null))).EsRepetida);

        var cerrado = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            sender.Send(new ActualizarEstadoRequerimientoCommand(stock, "CANCELADO", null, null)));
        Assert.Equal("REQUERIMIENTO_CERRADO", cerrado.Code);

        // CDU-21 manual conserva el mismo manejo de rechazos para una baja técnica.
        almacen.Respuestas.Enqueue(new ResurtidoAlmacenResult(null, "RECHAZADA", true));
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var rechazo = RequerimientosHelper.Crear(OrigenRequerimiento.BajaTecnica, "ALM", Epinefrina, 1,
            PrioridadRequerimiento.Normal, "Prueba de rechazo", "FAR-BAJ-RECHAZO", "SISTEMA");
        db.BitacoraIntermodular.Add(rechazo);
        await db.SaveChangesAsync();
        Assert.Equal(EstadoRequerimiento.Rechazado,
            (await sender.Send(new EnviarRequerimientoAlmacenCommand(rechazo.ReferenciaId!, null))).Estado);

        // Datos clínicos: no se envía a Almacén, se sigue a mano
        var noEnviable = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new EnviarRequerimientoAlmacenCommand(datos, null)));
        Assert.Equal("REQUERIMIENTO_NO_ENVIABLE", noEnviable.Code);
        await sender.Send(new ActualizarEstadoRequerimientoCommand(datos, "ENVIADO", "aux-uuid-1", "Solicitado a CE por teléfono"));
        await sender.Send(new ActualizarEstadoRequerimientoCommand(datos, "EN_PROCESO", "aux-uuid-1", null));
        var invalida = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            sender.Send(new ActualizarEstadoRequerimientoCommand(datos, "ENVIADO", null, null)));
        Assert.Equal("TRANSICION_INVALIDA", invalida.Code);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new ActualizarEstadoRequerimientoCommand(datos, "PENDIENTE", null, null)));
        var noExiste = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new ConsultarRequerimientoQuery("FAR-REQ-000000-NOEXISTE")));
        Assert.Equal("REQUERIMIENTO_NO_ENCONTRADO", noExiste.Code);
    }

    [Fact]
    public async Task EndpointsRequerimientos_RespetanRolesYFormatoContrato()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiReq_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

        var client = factory.CreateClient();
        var auxiliar = await ObtenerTokenAsync(client, RolesFarmacia.Auxiliar);
        var supervisor = await ObtenerTokenAsync(client, RolesFarmacia.Supervisor);
        var farmaceutico = await ObtenerTokenAsync(client, RolesFarmacia.Farmaceutico);

        var baja = await EnviarAsync(client, HttpMethod.Post, "/api/bajas-tecnicas", supervisor, new
        {
            data = new
            {
                type = "bajaTecnica",
                attributes = new { claveMedicamento = Albumina, numeroLote = "LOT-ALB-2026A", motivo = "DANO_FISICO", cantidad = 1, personalUuid = "sup-uuid-01" }
            }
        });
        Assert.Equal(HttpStatusCode.Created, baja.StatusCode);

        var lista = await EnviarAsync(client, HttpMethod.Get, "/api/requerimientos?origen=BAJA_TECNICA", auxiliar);
        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        string folio;
        using (var json = await JsonDocument.ParseAsync(await lista.Content.ReadAsStreamAsync()))
        {
            Assert.Equal("requerimientos", json.RootElement.GetProperty("data").GetProperty("type").GetString());
            var item = Assert.Single(json.RootElement.GetProperty("data").GetProperty("attributes").EnumerateArray());
            folio = item.GetProperty("folioRequerimiento").GetString()!;
            Assert.Equal("PENDIENTE", item.GetProperty("estado").GetString());
            Assert.False(item.TryGetProperty("esRepetida", out _));
            Assert.False(item.TryGetProperty("bitacoraId", out _));
        }

        var envio = await EnviarAsync(client, HttpMethod.Post, $"/api/requerimientos/{folio}/envio", auxiliar,
            new { data = new { type = "requerimiento", attributes = new { personalUuid = "aux-uuid-1" } } });
        Assert.Equal(HttpStatusCode.OK, envio.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await envio.Content.ReadAsStreamAsync()))
        {
            var attrs = json.RootElement.GetProperty("data").GetProperty("attributes");
            Assert.Equal("ENVIADO", attrs.GetProperty("estado").GetString());
            Assert.StartsWith("ALM-REQ-SIM-", attrs.GetProperty("folioExterno").GetString());
        }

        var cambio = new { data = new { type = "requerimiento", attributes = new { estado = "EN_PROCESO", personalUuid = "aux-uuid-1" } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Put, $"/api/requerimientos/{folio}/estado", farmaceutico, cambio)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Put, $"/api/requerimientos/{folio}/estado", auxiliar, cambio)).StatusCode);

        var detalle = await EnviarAsync(client, HttpMethod.Get, $"/api/requerimientos/{folio}", farmaceutico);
        Assert.Equal(HttpStatusCode.OK, detalle.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await detalle.Content.ReadAsStreamAsync()))
        {
            Assert.Equal(3, json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("historial").GetArrayLength());
        }

        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(client, HttpMethod.Get, "/api/requerimientos/FAR-REQ-000000-NOEXISTE", auxiliar)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(client, HttpMethod.Get, "/api/requerimientos?estado=PERDIDO", auxiliar)).StatusCode);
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

    /// <summary>
    /// Almacén con respuestas configurables para probar el envío de requerimientos.
    /// </summary>
    private sealed class AlmacenFalso : IAlmacenClient
    {
        public Queue<ResurtidoAlmacenResult> Respuestas { get; } = new();

        public List<(string Clave, int Cantidad, string Folio, string Prioridad)> Solicitudes { get; } = [];

        public Task<ResurtidoAlmacenResult> SolicitarResurtidoAsync(
            string claveMedicamento, int cantidadSolicitada, string folioReferencia, string prioridad, CancellationToken cancellationToken = default)
        {
            Solicitudes.Add((claveMedicamento, cantidadSolicitada, folioReferencia, prioridad));
            return Task.FromResult(Respuestas.TryDequeue(out var r) ? r : new ResurtidoAlmacenResult("SOL-FALSO", "RECIBIDA", true));
        }

        public Task<SeguimientoSolicitudAlmacenResult> ConsultarSeguimientoAsync(string folioSolicitud, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SeguimientoSolicitudAlmacenResult(folioSolicitud, "SURTIDA", [], true, true));

        public Task<ComprobanteSalidaAlmacenResult> ObtenerComprobanteAsync(string folioSolicitud, string folioSalida, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ComprobanteSalidaAlmacenResult(folioSolicitud, folioSalida, [], DisponibilidadRemision.NoDisponible));

        public Task<AcuseAlmacenResult> ConfirmarAcuseAsync(string folioSalida, IReadOnlyList<PartidaAcuseAlmacen> partidas, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AcuseAlmacenResult(EstadoAcuseAlmacen.Enviado, true));
    }
}
