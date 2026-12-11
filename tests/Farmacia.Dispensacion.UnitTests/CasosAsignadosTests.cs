using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class CasosAsignadosTests
{
    private const string Metformina = "010000104200";
    private const string Paracetamol = "010000010400";

    private static async Task<ServiceProvider> CrearContenedorAsync(string dbName, IAlmacenClient? almacen = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["UseInMemoryDatabase"] = "true",
            ["InMemoryDatabaseName"] = dbName,
            ["Modulos:TrabajoSocial:Modo"] = "Simulado",
            ["Modulos:Almacen:Modo"] = "Simulado"
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config, dbName);
        if (almacen is not null) services.AddSingleton(almacen);
        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await DatabaseSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<IWriteDbContext>());
        return provider;
    }

    [Fact]
    public async Task Cdu22_EnvioAvanzaAEnTransitoYGuardaAcuseConUsuarioYFecha()
    {
        await using var provider = await CrearContenedorAsync($"Cdu22_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        db.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear("URG", "FAR-ENV-TEST", "CARRO_ROJO", new { pedido = 1 }));
        await db.SaveChangesAsync();

        var transito = await sender.Send(new MarcarEnvioEnTransitoCommand("FAR-ENV-TEST", "farmaceutico-01"));
        Assert.Equal(EstadoEnvioIntermodular.EnTransito, transito.Estado);
        Assert.Equal("CARRO_ROJO", transito.TipoEnvio);

        var entregado = await sender.Send(new RegistrarAcuseEnvioCommand("FAR-ENV-TEST", "urgencias-04", "Recibido en carro rojo."));
        Assert.Equal(EstadoEnvioIntermodular.Entregado, entregado.Estado);
        Assert.True(entregado.Acuse);
        Assert.Equal("urgencias-04", entregado.AcusePor);
        Assert.NotNull(entregado.FechaAcuse);
        Assert.Equal(3, entregado.Historial.Count);
    }

    [Fact]
    public async Task Cdu29_HojaEsCiegaYElConteoAplicaAjusteJustificadoConAuditoria()
    {
        await using var provider = await CrearContenedorAsync($"Cdu29_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var existencia = await db.Existencias.Include(e => e.Lote).ThenInclude(l => l!.Medicamento).FirstAsync();
        var saldoEsperado = existencia.CantidadExistente;
        var hoja = await sender.Send(new IniciarAuditoriaInventarioCommand(existencia.AlmacenId, existencia.UbicacionFisica, "supervisor-01"));
        var renglon = Assert.Single(hoja.Renglones);
        Assert.Equal("ABIERTA", hoja.Estado);
        Assert.Null(renglon.CantidadFisica);
        Assert.Null(renglon.Diferencia);

        var cerrada = await sender.Send(new RegistrarConteoInventarioCommand(hoja.Folio, "supervisor-01",
            [new RegistrarConteoItem(renglon.DetalleId, saldoEsperado + 3, "Conteo físico de anaquel.")]));
        Assert.Equal("CERRADA", cerrada.Estado);
        Assert.Equal(3, Assert.Single(cerrada.Renglones).Diferencia);
        Assert.Equal(saldoEsperado + 3, await db.Existencias.Where(e => e.ExistenciaId == existencia.ExistenciaId).Select(e => e.CantidadExistente).SingleAsync());
        Assert.Contains(await db.MovimientosInventario.ToListAsync(), x => x.TipoMovimiento == TipoMovimientoInventario.Ajuste && x.Referencia == hoja.Folio);
        Assert.Contains(await db.BitacoraIntermodular.ToListAsync(), x => x.TipoOperacion == TipoOperacionBitacora.AjusteInventarioFisico && x.ModuloDestino == "SEG");
    }

    [Fact]
    public async Task Cdu31_TraspasoEsIdempotenteYConsumoReponeElSubalmacen()
    {
        await using var provider = await CrearContenedorAsync($"Cdu31_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var lote = await db.Lotes.Include(l => l.Medicamento).FirstAsync(l => l.Medicamento!.ClaveInstitucional == Metformina);
        var central = await db.Almacenes.SingleAsync(a => a.Tipo == "CENTRAL");
        var urgencias = await db.Almacenes.SingleAsync(a => a.Tipo == "SUBALMACEN" && a.Nombre.Contains("Urgencias"));
        var origen = await db.Existencias.SingleAsync(e => e.AlmacenId == central.AlmacenId && e.LoteId == lote.LoteId);
        var saldoCentral = origen.CantidadExistente;

        var solicitud = new CrearTransferenciaInternaCommand(lote.LoteId, central.AlmacenId, urgencias.AlmacenId, 5, "PRUEBA-TRF-1", "aux-01");
        var transferencia = await sender.Send(solicitud);
        var repetida = await sender.Send(solicitud);
        Assert.False(transferencia.EsRepetida);
        Assert.True(repetida.EsRepetida);
        Assert.Equal(transferencia.Folio, repetida.Folio);
        Assert.Equal(saldoCentral - 5, (await db.Existencias.SingleAsync(e => e.AlmacenId == central.AlmacenId && e.LoteId == lote.LoteId)).CantidadExistente);
        Assert.Equal(5, (await db.Existencias.SingleAsync(e => e.AlmacenId == urgencias.AlmacenId && e.LoteId == lote.LoteId)).CantidadExistente);

        var reposicion = await sender.Send(new RegistrarConsumoCarroCommand(urgencias.AlmacenId, "USO-CARRO-1", "aux-01",
            [new PartidaConsumoCarro(Metformina, 2)]));
        Assert.Equal("RECIBIDO", reposicion.Estado);
        Assert.False(reposicion.EsRepetida);
        var saldoUrgencias = await (from e in db.Existencias
                                    join l in db.Lotes on e.LoteId equals l.LoteId
                                    where e.AlmacenId == urgencias.AlmacenId && l.MedicamentoId == lote.MedicamentoId
                                    select e.CantidadExistente).SumAsync();
        Assert.Equal(5, saldoUrgencias);
        Assert.Contains(await db.Despachos.ToListAsync(), d => d.TipoDespacho == TipoDespachoHospitalario.CarroRojo && d.Estado == EstadoDespacho.Recibido);
    }

    [Fact]
    public async Task Cdu28_AltaDeCatalogoRegistraCambioConsultablePorLosModulos()
    {
        await using var provider = await CrearContenedorAsync($"Cdu28_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var medicamento = await sender.Send(new ConfigurarMedicamentoCommand(null, "999999999999", "Medicamento de prueba",
            "10 mg", "Tableta", ["ORAL"], "Pruebas", null, false, false));
        Assert.True(medicamento.Creado);
        Assert.True(medicamento.Id > 0);
        var cambio = await sender.Send(new ConsultarCambiosCatalogoQuery(DateTimeOffset.UtcNow.AddMinutes(-1)));
        var item = Assert.Single(cambio);
        Assert.Equal(medicamento.ClaveInstitucional, item.ClaveMedicamento);
        using var json = JsonDocument.Parse(item.Detalle!);
        Assert.Equal(medicamento.Id, json.RootElement.GetProperty("medicamentoId").GetInt64());
        Assert.Contains(await db.BitacoraIntermodular.ToListAsync(), x => x.TipoOperacion == TipoOperacionBitacora.CatalogoMedicamentoActualizado);
    }

    [Fact]
    public async Task Cdu25_AlternativaDisponibleRequiereAprobacionAntesDeActualizarLaReceta()
    {
        await using var provider = await CrearContenedorAsync($"Cdu25_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var origen = await db.Medicamentos.SingleAsync(m => m.ClaveInstitucional == Metformina);
        var alternativo = await db.Medicamentos.SingleAsync(m => m.ClaveInstitucional == Paracetamol);
        var receta = new Receta
        {
            Folio = "REC-ALT-001", PacienteReferencia = "paciente-01", MedicoCedula = "1234567",
            FechaPrescripcion = DateTimeOffset.UtcNow, FechaVigencia = DateOnly.FromDateTime(DateTime.Today.AddDays(5)),
            Origen = "CE", Estado = EstadoReceta.Recibida
        };
        db.Recetas.Add(receta);
        await db.SaveChangesAsync();
        var partida = new DetalleReceta
        {
            RecetaId = receta.RecetaId, MedicamentoId = origen.MedicamentoId, Dosis = "850 mg",
            ViaAdministracion = "ORAL", CantidadPrescrita = 10
        };
        db.DetallesReceta.Add(partida);
        db.AlternativasTerapeuticas.Add(new AlternativaTerapeutica
        {
            MedicamentoOrigenId = origen.MedicamentoId, MedicamentoAlternativoId = alternativo.MedicamentoId,
            Justificacion = "Equivalencia terapéutica institucional", RequiereAutorizacionMedica = true, Activa = true
        });
        await db.SaveChangesAsync();

        var sugerencias = await sender.Send(new ConsultarAlternativasTerapeuticasQuery(Metformina));
        Assert.Contains(sugerencias, x => x.ClaveMedicamento == Paracetamol && x.CantidadDisponible > 0);
        var propuesta = await sender.Send(new ProponerAlternativaCommand("REC-ALT-001", Metformina, Paracetamol, "far-01"));
        Assert.Equal("PENDIENTE_AUTORIZACION_MEDICA", propuesta.Estado);
        Assert.Equal(origen.MedicamentoId, (await db.DetallesReceta.SingleAsync(d => d.DetalleRecetaId == partida.DetalleRecetaId)).MedicamentoId);

        var autorizada = await sender.Send(new AutorizarAlternativaCommand(propuesta.FolioPropuesta, "medico-01"));
        Assert.Equal("AUTORIZADA", autorizada.Estado);
        Assert.Equal(alternativo.MedicamentoId, (await db.DetallesReceta.SingleAsync(d => d.DetalleRecetaId == partida.DetalleRecetaId)).MedicamentoId);
    }

    [Fact]
    public async Task Cdu30_ReglaClinicaConfiguradaSeAplicaEnLaSiguienteValidacion()
    {
        await using var provider = await CrearContenedorAsync($"Cdu30_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        await sender.Send(new ConfigurarReglaInteraccionCommand(null, Metformina, Paracetamol,
            "GRAVE", "Riesgo de interacción de prueba", "Revisar administración."));

        var resultado = await sender.Send(new EvaluarInteraccionesCommand("paciente-cdu30", null, "far-01",
            [new PartidaValidacionClinicaItem(Metformina), new PartidaValidacionClinicaItem(Paracetamol)]));
        Assert.Contains(resultado.Interacciones, x => x.Severidad == "GRAVE");
    }

    [Fact]
    public async Task Cdu24_ConsultaEstadoDeAlmacenNoActivaCanjeHastaRecepcionFisica()
    {
        var fake = new AlmacenSimulado("SURTIDA");
        await using var provider = await CrearContenedorAsync($"Cdu24_{Guid.NewGuid():N}", fake);
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var registro = RequerimientosHelper.Crear(OrigenRequerimiento.StockMinimo, "ALM", Metformina, 5,
            PrioridadRequerimiento.Alta, "Desabasto", null, "SISTEMA");
        var detalle = RequerimientosHelper.Leer(registro);
        RequerimientosHelper.CambiarEstado(registro, detalle, EstadoRequerimiento.Enviado, "SISTEMA", "Solicitud aceptada.", "ALM-REQ-TEST");
        db.BitacoraIntermodular.Add(registro);
        await db.SaveChangesAsync();

        var antes = await sender.Send(new ConsultarSeguimientoResurtidoQuery(registro.ReferenciaId!));
        Assert.Equal("SURTIDA", antes.EstadoAlmacen);
        Assert.False(antes.RecepcionFisicaConfirmada);

        await ConsultarSeguimientoResurtidoHandler.AplicarRecepcionFisicaAsync(
            db, "ALM-REQ-TEST", "FAR-RCP-TEST", "aux-01", CancellationToken.None);
        await db.SaveChangesAsync();
        var despues = await sender.Send(new ConsultarSeguimientoResurtidoQuery(registro.ReferenciaId!));
        Assert.True(despues.RecepcionFisicaConfirmada);
        Assert.Contains(await db.BitacoraIntermodular.ToListAsync(), x => x.TipoOperacion == TipoOperacionBitacora.ValesDisponiblesCanje);
    }

    private sealed class AlmacenSimulado(string estado) : IAlmacenClient
    {
        public Task<ResurtidoAlmacenResult> SolicitarResurtidoAsync(string claveMedicamento, int cantidadSolicitada,
            string folioReferencia, string prioridad, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ResurtidoAlmacenResult("ALM-REQ-TEST", "RECIBIDA", true));

        public Task<SeguimientoSolicitudAlmacenResult> ConsultarSeguimientoAsync(string folioSolicitud,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new SeguimientoSolicitudAlmacenResult(folioSolicitud, estado, ["ALM-SAL-TEST"], true, true));

        public Task<ComprobanteSalidaAlmacenResult> ObtenerComprobanteAsync(string folioSolicitud, string folioSalida,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ComprobanteSalidaAlmacenResult(folioSolicitud, folioSalida, [], DisponibilidadRemision.NoDisponible));

        public Task<AcuseAlmacenResult> ConfirmarAcuseAsync(string folioSalida,
            IReadOnlyList<PartidaAcuseAlmacen> partidas, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AcuseAlmacenResult(EstadoAcuseAlmacen.Enviado, true));
    }
}
