using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.BajasTecnicas;
using Farmacia.Dispensacion.Application.Features.Caducidades;
using Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;
using Farmacia.Dispensacion.Application.Features.LibroControl;
using Farmacia.Dispensacion.Application.Features.Lotes;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.ConfirmarEntrega;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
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

public sealed class InventarioControladosTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";
    private const string Metformina = "010000104200";
    private const string Paracetamol = "010000010400";
    private const string Albumina = "010000382000";
    private const string Morfina = "010000210200";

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

    /// <summary>
    /// Agrega lotes de Paracetamol con distintas caducidades para el semáforo y la baja técnica.
    /// </summary>
    private static async Task SembrarLotesCaducidadAsync(IServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var paracetamol = await db.Medicamentos.SingleAsync(m => m.ClaveInstitucional == Paracetamol);
        var central = await db.Almacenes.OrderBy(a => a.AlmacenId).FirstAsync();

        var lotes = new[]
        {
            new Lote { MedicamentoId = paracetamol.MedicamentoId, NumeroLote = "LOT-PAR-ROJO", FechaCaducidad = hoy.AddMonths(1), Estado = EstadoLote.Activo },
            new Lote { MedicamentoId = paracetamol.MedicamentoId, NumeroLote = "LOT-PAR-AMA", FechaCaducidad = hoy.AddMonths(4), Estado = EstadoLote.Activo },
            new Lote { MedicamentoId = paracetamol.MedicamentoId, NumeroLote = "LOT-PAR-CAD", FechaCaducidad = hoy.AddDays(-5), Estado = EstadoLote.Activo },
            new Lote { MedicamentoId = paracetamol.MedicamentoId, NumeroLote = "LOT-PAR-BLQ", FechaCaducidad = hoy.AddMonths(1), Estado = EstadoLote.Bloqueado }
        };
        db.Lotes.AddRange(lotes);
        await db.SaveChangesAsync();

        db.Existencias.AddRange(lotes.Select(l => new Existencia
        {
            LoteId = l.LoteId,
            AlmacenId = central.AlmacenId,
            CantidadExistente = 10,
            CantidadReservada = 0,
            UbicacionFisica = "Anaquel B-09"
        }));
        await db.SaveChangesAsync();
    }

    private static RecibirRecetaCommand CrearReceta(string folioReferencia, int cantidad) =>
        new(
            ModuloOrigen: "CE",
            FolioReferencia: folioReferencia,
            PacienteUuid: "pac-blq-1",
            MedicoPersonalUuid: "med-1",
            CedulaMedico: "1234567",
            CedulaTrabajoSocial: "TS-BLQ-01",
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas: [new PartidaRecetaItem(Metformina, "850 mg", "ORAL", 12, 10, cantidad)]);

    [Fact]
    public async Task BloqueoLote_Cdu15_ImpideDispensarRegistraInmovilizacionYSePuedeLiberarORetirar()
    {
        await using var provider = await CrearContenedorAsync($"Blq_{Guid.NewGuid():N}");
        string folioReceta;

        using (var scope = provider.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            // La receta reserva 20 piezas del lote más próximo a caducar (LOT-MET-2026A)
            var receta = await sender.Send(CrearReceta("CE-BLQ-001", 20));
            Assert.Equal(EstadoReceta.ListaParaRecoger, receta.Estado);
            folioReceta = receta.FolioReceta;

            var bloqueo = await sender.Send(new CambiarEstadoLoteCommand(
                "010.000.1042.00", "LOT-MET-2026A", "bloquear", "Alerta COFEPRIS por contaminación", "COFEPRIS-2026-118", "sup-uuid-01"));
            Assert.False(bloqueo.EsRepetida);
            Assert.StartsWith("FAR-BLQ-", bloqueo.FolioMovimiento);
            Assert.Equal(EstadoLote.Activo, bloqueo.EstadoAnterior);
            Assert.Equal(EstadoLote.Bloqueado, bloqueo.Estado);
            Assert.Equal(60, bloqueo.PiezasInmovilizadas);
            Assert.Equal(20, bloqueo.PiezasReservadasAfectadas);
            Assert.Equal("Anaquel A-01", Assert.Single(bloqueo.Ubicaciones).UbicacionFisica);

            var repetido = await sender.Send(new CambiarEstadoLoteCommand(
                Metformina, "LOT-MET-2026A", "BLOQUEAR", "Alerta COFEPRIS por contaminación", null, "sup-uuid-01"));
            Assert.True(repetido.EsRepetida);
            Assert.Equal(bloqueo.FolioMovimiento, repetido.FolioMovimiento);

            // El bloqueo aplica de inmediato: FAR-2 ya no cuenta el lote bloqueado
            var existencias = await sender.Send(new ConsultarExistenciasQuery(Metformina));
            Assert.Equal(150, existencias.CantidadDisponible);
        }

        using (var scope = provider.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            // La reserva previa sobre el lote bloqueado ya no puede salir por ventanilla
            var entrega = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new ConfirmarEntregaCommand(
                folioReceta, "aux-uuid-1", PacienteUuidConfirmado: "pac-blq-1", IdentidadConfirmada: true)));
            Assert.Equal("LOTE_BLOQUEADO", entrega.Code);
            Assert.Equal(409, entrega.StatusCode);
        }

        using (var scope = provider.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

            // Una receta nueva toma solo el lote activo
            await sender.Send(CrearReceta("CE-BLQ-002", 30));
            var metforminaId = await readDb.Medicamentos
                .Where(m => m.ClaveInstitucional == Metformina)
                .Select(m => m.MedicamentoId)
                .SingleAsync();
            var reservas = await readDb.Existencias
                .Where(e => e.Lote!.MedicamentoId == metforminaId)
                .Select(e => new { e.Lote!.NumeroLote, e.CantidadReservada })
                .ToDictionaryAsync(e => e.NumeroLote, e => e.CantidadReservada);
            Assert.Equal(20, reservas["LOT-MET-2026A"]);
            Assert.Equal(30, reservas["LOT-MET-2026B"]);

            var eventos = await readDb.BitacoraIntermodular
                .Where(b => b.TipoOperacion == TipoOperacionBitacora.BloqueoLote)
                .Select(b => b.ModuloDestino)
                .ToListAsync();
            Assert.Equal(["ALM", "FAR"], eventos.Order().ToList());

            // Liberación por alerta descartada: la entrega vuelve a ser posible
            var liberado = await sender.Send(new CambiarEstadoLoteCommand(
                Metformina, "LOT-MET-2026A", "LIBERAR", "Alerta descartada por COFEPRIS", "COFEPRIS-2026-118", "sup-uuid-01"));
            Assert.Equal(EstadoLote.Activo, liberado.Estado);
            var entrega = await sender.Send(new ConfirmarEntregaCommand(
                folioReceta, "aux-uuid-1", PacienteUuidConfirmado: "pac-blq-1", IdentidadConfirmada: true));
            Assert.Equal(EstadoReceta.Entregada, entrega.EstadoReceta);

            // El retiro es definitivo
            var retirado = await sender.Send(new CambiarEstadoLoteCommand(
                Metformina, "LOT-MET-2026B", "RETIRAR", "Retiro oficial del fabricante", null, "sup-uuid-01"));
            Assert.Equal(EstadoLote.Retirado, retirado.Estado);
            var noLiberable = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new CambiarEstadoLoteCommand(
                Metformina, "LOT-MET-2026B", "LIBERAR", "Intento de liberar", null, "sup-uuid-01")));
            Assert.Equal("LOTE_RETIRADO", noLiberable.Code);

            // Liberar un lote que nunca se bloqueó no cambia nada: respuesta repetida sin folio
            var yaActivo = await sender.Send(new CambiarEstadoLoteCommand(
                Paracetamol, "LOT-PAR-2026A", "LIBERAR", "Sin bloqueo previo", null, "sup-uuid-01"));
            Assert.True(yaActivo.EsRepetida);
            Assert.Null(yaActivo.FolioMovimiento);

            var sinLote = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new CambiarEstadoLoteCommand(
                Metformina, "LOT-NO-EXISTE", "BLOQUEAR", "Prueba", null, "sup-uuid-01")));
            Assert.Equal("LOTE_NO_ENCONTRADO", sinLote.Code);

            await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new CambiarEstadoLoteCommand(
                Metformina, "LOT-MET-2026A", "BLOQUEAR", "Sin responsable", null, "")));
        }
    }

    [Fact]
    public async Task SemaforoCaducidades_Cdu19_ClasificaPorColorYGeneraUnReportePorDia()
    {
        await using var provider = await CrearContenedorAsync($"Sem_{Guid.NewGuid():N}");
        await SembrarLotesCaducidadAsync(provider);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var rojo = Assert.Single(await sender.Send(new ConsultarSemaforoCaducidadesQuery("rojo", null)));
        Assert.Equal("LOT-PAR-ROJO", rojo.NumeroLote); // el lote bloqueado no se clasifica
        Assert.Equal("Paracetamol", rojo.NombreGenerico);

        Assert.Equal("LOT-PAR-AMA", Assert.Single(await sender.Send(new ConsultarSemaforoCaducidadesQuery("AMARILLO", null))).NumeroLote);

        var caducado = Assert.Single(await sender.Send(new ConsultarSemaforoCaducidadesQuery(ColorSemaforo.Caducado, null)));
        Assert.Equal("LOT-PAR-CAD", caducado.NumeroLote);
        Assert.Equal(-5, caducado.DiasParaCaducar);

        var paracetamol = await sender.Send(new ConsultarSemaforoCaducidadesQuery(null, "010.000.0104.00"));
        Assert.Equal(["LOT-PAR-CAD", "LOT-PAR-ROJO", "LOT-PAR-AMA", "LOT-PAR-2026A"], paracetamol.Select(l => l.NumeroLote).ToList());
        Assert.Equal(ColorSemaforo.Verde, paracetamol[^1].Color);

        var reporte = await sender.Send(new GenerarReporteCaducidadesCommand());
        Assert.False(reporte.EsRepetida);
        Assert.Equal(1, reporte.LotesRojo);
        Assert.Equal(1, reporte.LotesCaducados);

        var repetido = await sender.Send(new GenerarReporteCaducidadesCommand());
        Assert.True(repetido.EsRepetida);

        var registro = await readDb.BitacoraIntermodular.SingleAsync(b => b.TipoOperacion == TipoOperacionBitacora.ReporteCaducidades);
        Assert.Equal("ALM", registro.ModuloDestino);
        Assert.Contains("LOT-PAR-ROJO", registro.Detalle);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new ConsultarSemaforoCaducidadesQuery("AZUL", null)));
    }

    [Fact]
    public async Task BajaTecnica_Cdu20_DescuentaLevantaActaYPublicaRequerimientoDeReposicion()
    {
        await using var provider = await CrearContenedorAsync($"Baja_{Guid.NewGuid():N}");
        await SembrarLotesCaducidadAsync(provider);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var baja = await sender.Send(new RegistrarBajaTecnicaCommand(
            Paracetamol, "LOT-PAR-CAD", "CADUCIDAD", null, "sup-uuid-01", "SEM-2026-12-10", "Detectado en semáforo"));
        Assert.False(baja.EsRepetida);
        Assert.StartsWith("FAR-BAJ-", baja.FolioBaja);
        Assert.StartsWith("FAR-REQ-", baja.FolioRequerimiento);
        Assert.Equal(10, baja.CantidadBaja);
        Assert.Equal(EstadoLote.Retirado, baja.EstadoLote);
        Assert.Equal("sup-uuid-01", baja.Responsable);

        var lote = await readDb.Lotes.SingleAsync(l => l.NumeroLote == "LOT-PAR-CAD");
        Assert.Equal(0, (await readDb.Existencias.SingleAsync(e => e.LoteId == lote.LoteId)).CantidadExistente);
        var movimiento = await readDb.MovimientosInventario.SingleAsync(m => m.Referencia == baja.FolioBaja);
        Assert.Equal(TipoMovimientoInventario.Ajuste, movimiento.TipoMovimiento);
        Assert.Equal(10, movimiento.Cantidad);

        var requerimiento = await readDb.BitacoraIntermodular.SingleAsync(b => b.TipoOperacion == TipoOperacionBitacora.RequerimientoReposicion);
        Assert.Equal("ALM", requerimiento.ModuloDestino);
        Assert.False(requerimiento.Acuse);
        Assert.Equal(baja.FolioRequerimiento, requerimiento.ReferenciaId);

        // Mismo folioReferencia: no se descuenta otra vez
        var repetida = await sender.Send(new RegistrarBajaTecnicaCommand(
            Paracetamol, "LOT-PAR-CAD", "CADUCIDAD", null, "sup-uuid-01", "SEM-2026-12-10", null));
        Assert.True(repetida.EsRepetida);
        Assert.Equal(baja.FolioBaja, repetida.FolioBaja);

        var acta = await sender.Send(new ConsultarBajaTecnicaQuery(baja.FolioBaja));
        Assert.Equal(baja.CantidadBaja, acta.CantidadBaja);
        Assert.Equal(MotivoBajaTecnica.Caducidad, acta.Motivo);

        // Pérdida de frío parcial sobre Albúmina (red fría): el lote sigue activo con el resto
        var frio = await sender.Send(new RegistrarBajaTecnicaCommand(
            Albumina, "LOT-ALB-2026A", "PERDIDA_CADENA_FRIO", 5, "sup-uuid-01", null, null));
        Assert.Equal(EstadoLote.Activo, frio.EstadoLote);
        Assert.Equal(15, (await readDb.Existencias.SingleAsync(e => e.Lote!.NumeroLote == "LOT-ALB-2026A")).CantidadExistente);

        var noCaducado = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new RegistrarBajaTecnicaCommand(
            Paracetamol, "LOT-PAR-2026A", "CADUCIDAD", null, "sup-uuid-01", null, null)));
        Assert.Equal("LOTE_NO_CADUCADO", noCaducado.Code);

        var sinRedFria = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new RegistrarBajaTecnicaCommand(
            Paracetamol, "LOT-PAR-2026A", "PERDIDA_CADENA_FRIO", null, "sup-uuid-01", null, null)));
        Assert.Equal("MEDICAMENTO_SIN_RED_FRIA", sinRedFria.Code);

        var excede = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new RegistrarBajaTecnicaCommand(
            Albumina, "LOT-ALB-2026A", "DANO_FISICO", 100, "sup-uuid-01", null, null)));
        Assert.Equal("CANTIDAD_EXCEDE_DISPONIBLE", excede.Code);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new RegistrarBajaTecnicaCommand(
            Albumina, "LOT-ALB-2026A", "ROBO", 1, "sup-uuid-01", null, null)));
    }

    [Fact]
    public async Task LibroControl_Cdu13_SaldoContinuoSoloInsercionYPistaDeAuditoria()
    {
        await using var provider = await CrearContenedorAsync($"Lib_{Guid.NewGuid():N}");

        using (var scope = provider.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            var entrada = await sender.Send(new RegistrarAsientoLibroCommand(
                "010.000.2102.00", "LOT-MOR-2026A", "ENTRADA", 25, null, null, null, "resp-san-01", null, "Inventario inicial"));
            Assert.StartsWith("FAR-LIB-", entrada.FolioAsiento);
            Assert.Equal(0, entrada.SaldoAnterior);
            Assert.Equal(25, entrada.SaldoResultante);
            Assert.Equal("Farmacia Central", entrada.Almacen);

            var salida = await sender.Send(new RegistrarAsientoLibroCommand(
                Morfina, "LOT-MOR-2026A", "salida", 3, null, "FAR-REC-261210-0000AAAA", "7654321", "resp-san-01", "Farmacia Central", null));
            Assert.Equal(25, salida.SaldoAnterior);
            Assert.Equal(22, salida.SaldoResultante);
            Assert.Equal("7654321", salida.CedulaMedico);

            Assert.Equal(20, (await sender.Send(new RegistrarAsientoLibroCommand(
                Morfina, "LOT-MOR-2026A", "AJUSTE", 2, "NEGATIVO", null, null, "resp-san-01", null, "Ampolleta rota"))).SaldoResultante);
            Assert.Equal(21, (await sender.Send(new RegistrarAsientoLibroCommand(
                Morfina, "LOT-MOR-2026A", "DEVOLUCION", 1, null, "FAR-DEV-261210-0000BBBB", null, "resp-san-01", null, null))).SaldoResultante);

            var insuficiente = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new RegistrarAsientoLibroCommand(
                Morfina, "LOT-MOR-2026A", "SALIDA", 50, null, "FAR-REC-X", "7654321", "resp-san-01", null, null)));
            Assert.Equal("SALDO_INSUFICIENTE", insuficiente.Code);

            await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new RegistrarAsientoLibroCommand(
                Morfina, "LOT-MOR-2026A", "SALIDA", 1, null, null, null, "resp-san-01", null, null)));
            await Assert.ThrowsAsync<ValidationException>(() => sender.Send(new RegistrarAsientoLibroCommand(
                Morfina, "LOT-MOR-2026A", "AJUSTE", 1, null, null, null, "resp-san-01", null, null)));

            var noControlado = await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new RegistrarAsientoLibroCommand(
                Paracetamol, "LOT-PAR-2026A", "ENTRADA", 1, null, null, null, "resp-san-01", null, null)));
            Assert.Equal("MEDICAMENTO_NO_CONTROLADO", noControlado.Code);

            var libro = await sender.Send(new ConsultarLibroControlQuery(Morfina, "LOT-MOR-2026A"));
            Assert.Equal([25, 22, 20, 21], libro.Select(a => a.SaldoResultante).ToList());
            Assert.Equal("FAR-REC-261210-0000AAAA", libro[1].FolioReceta);
            Assert.Equal("7654321", libro[1].CedulaMedico);
            Assert.All(libro, a => Assert.StartsWith("FAR-LIB-", a.FolioAsiento));

            var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();
            Assert.Equal(4, await readDb.BitacoraIntermodular.CountAsync(b =>
                b.TipoOperacion == TipoOperacionBitacora.AuditoriaLibroControl && b.ModuloDestino == "SEG"));
        }

        // Los asientos no se editan ni se borran
        using (var scope = provider.CreateScope())
        {
            var writeDb = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
            var asiento = await writeDb.LibroControl.OrderBy(r => r.RegistroId).FirstAsync();
            asiento.Cantidad = 999;
            var edicion = await Assert.ThrowsAsync<BusinessRuleException>(() => writeDb.SaveChangesAsync());
            Assert.Equal("LIBRO_CONTROL_INMUTABLE", edicion.Code);
        }

        using (var scope = provider.CreateScope())
        {
            var writeDb = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
            writeDb.LibroControl.Remove(await writeDb.LibroControl.FirstAsync());
            await Assert.ThrowsAsync<BusinessRuleException>(() => writeDb.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task EndpointsInventarioYControlados_RespetanRolesYFormatoContrato()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiInv_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false"
                });
            });
        });

        var client = factory.CreateClient();
        var auxiliar = await ObtenerTokenAsync(client, RolesFarmacia.Auxiliar);
        var supervisor = await ObtenerTokenAsync(client, RolesFarmacia.Supervisor);
        var responsable = await ObtenerTokenAsync(client, RolesFarmacia.ResponsableSanitario);

        var bloqueoBody = Envolver("bloqueoLote", new
        {
            claveMedicamento = "010.000.0611.00",
            numeroLote = "LOT-EPI-2026A",
            accion = "BLOQUEAR",
            motivo = "Alerta sanitaria",
            folioAlertaSanitaria = "COFEPRIS-2026-200",
            personalUuid = "sup-uuid-01"
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Post, "/api/lotes/bloqueos", auxiliar, bloqueoBody)).StatusCode);
        var bloqueo = await EnviarAsync(client, HttpMethod.Post, "/api/lotes/bloqueos", supervisor, bloqueoBody);
        Assert.Equal(HttpStatusCode.Created, bloqueo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Post, "/api/lotes/bloqueos", supervisor, bloqueoBody)).StatusCode);

        var semaforo = await EnviarAsync(client, HttpMethod.Get, "/api/caducidades/semaforo?color=VERDE", auxiliar);
        Assert.Equal(HttpStatusCode.OK, semaforo.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await semaforo.Content.ReadAsStreamAsync()))
        {
            Assert.Equal("semaforoCaducidades", json.RootElement.GetProperty("data").GetProperty("type").GetString());
            var primero = json.RootElement.GetProperty("data").GetProperty("attributes")[0];
            Assert.False(primero.TryGetProperty("loteId", out _));
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", primero.GetProperty("fechaCaducidad").GetString());
        }

        var bajaBody = Envolver("bajaTecnica", new
        {
            claveMedicamento = Albumina,
            numeroLote = "LOT-ALB-2026A",
            motivo = "PERDIDA_CADENA_FRIO",
            cantidad = 2,
            personalUuid = "sup-uuid-01",
            folioReferencia = "ALERTA-RF-02-001"
        });
        var baja = await EnviarAsync(client, HttpMethod.Post, "/api/bajas-tecnicas", supervisor, bajaBody);
        Assert.Equal(HttpStatusCode.Created, baja.StatusCode);
        string folioBaja;
        using (var json = await JsonDocument.ParseAsync(await baja.Content.ReadAsStreamAsync()))
        {
            folioBaja = json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioBaja").GetString()!;
        }

        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Post, "/api/bajas-tecnicas", supervisor, bajaBody)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(client, HttpMethod.Get, $"/api/bajas-tecnicas/{folioBaja}", supervisor)).StatusCode);

        var asientoBody = Envolver("asientoLibroControl", new
        {
            claveMedicamento = Morfina,
            numeroLote = "LOT-MOR-2026A",
            tipoRegistro = "ENTRADA",
            cantidad = 10,
            personalUuid = "resp-san-01"
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, HttpMethod.Post, "/api/libro-control/asientos", supervisor, asientoBody)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(client, HttpMethod.Post, "/api/libro-control/asientos", responsable, asientoBody)).StatusCode);

        var libro = await EnviarAsync(client, HttpMethod.Get, $"/api/libro-control?claveMedicamento={Morfina}", supervisor);
        Assert.Equal(HttpStatusCode.OK, libro.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await libro.Content.ReadAsStreamAsync()))
        {
            Assert.Equal(10, json.RootElement.GetProperty("data").GetProperty("attributes")[0].GetProperty("saldoResultante").GetInt32());
        }

        var sinClave = await EnviarAsync(client, HttpMethod.Get, "/api/libro-control", supervisor);
        Assert.Equal(HttpStatusCode.BadRequest, sinClave.StatusCode);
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
