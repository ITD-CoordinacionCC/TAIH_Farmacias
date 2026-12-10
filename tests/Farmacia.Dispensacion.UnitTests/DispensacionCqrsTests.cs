using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;
using Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.Recetas.Queries.ObtenerRecetaPorFolio;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class DispensacionCqrsTests
{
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
        var writeDb = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();
        await DatabaseSeeder.SeedAsync(writeDb);
        return provider;
    }

    [Fact]
    public async Task RecibirReceta_ConStockSuficiente_AsignaPepsYReflejaEnReadDb()
    {
        var dbName = $"TestPeps_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        // Metformina (010000104200) tiene 60 en lote viejo y 150 en lote nuevo -> 210 total
        var cmd = new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-2026-001",
            PacienteUuid: "11111111-1111-1111-1111-111111111111",
            MedicoPersonalUuid: "22222222-2222-2222-2222-222222222222",
            CedulaMedico: "7654321",
            CedulaTrabajoSocial: "TS-2026-001",
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas:
            [
                new PartidaRecetaItem("010000104200", "850 mg", "ORAL", 12, 30, 70)
            ]);

        var res = await sender.Send(cmd);

        Assert.False(res.EsRepetida);
        Assert.Equal(EstadoReceta.ListaParaRecoger, res.Estado);
        Assert.Empty(res.FoliosVales);

        // Validar orden PEPS en detalle de dispensación: debe haber tomado primero los 60 del lote más próximo a caducar
        var lotesUsados = await readDb.DetallesDispensacion
            .Join(readDb.Lotes, dd => dd.LoteId, l => l.LoteId, (dd, l) => new { l.NumeroLote, dd.Cantidad })
            .OrderByDescending(x => x.Cantidad)
            .ToListAsync();

        Assert.Equal(2, lotesUsados.Count);
        Assert.Contains(lotesUsados, x => x.NumeroLote == "LOT-MET-2026A" && x.Cantidad == 60);
        Assert.Contains(lotesUsados, x => x.NumeroLote == "LOT-MET-2026B" && x.Cantidad == 10);

        // Validar Query contra Réplica Read-Only
        var existencias = await sender.Send(new ConsultarExistenciasQuery("010000104200"));
        Assert.True(existencias.Disponible);
        Assert.Equal(140, existencias.CantidadDisponible);

        var consultaReceta = await sender.Send(new ObtenerRecetaPorFolioQuery(res.FolioReceta));
        Assert.Equal("CE", consultaReceta.ModuloOrigen);
        Assert.Equal("CE-2026-001", consultaReceta.FolioReferencia);
    }

    [Fact]
    public async Task RecibirReceta_PedidoRepetido_EsIdempotenteYNoDuplicaReserva()
    {
        var dbName = $"TestIdem_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var cmd = new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-2026-DUP",
            PacienteUuid: "11111111-1111-1111-1111-111111111111",
            MedicoPersonalUuid: "22222222-2222-2222-2222-222222222222",
            CedulaMedico: "7654321",
            CedulaTrabajoSocial: null,
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas:
            [
                new PartidaRecetaItem("010000010400", "500 mg", "ORAL", 8, 5, 20)
            ]);

        var primera = await sender.Send(cmd);
        var segunda = await sender.Send(cmd);

        Assert.False(primera.EsRepetida);
        Assert.True(segunda.EsRepetida);
        Assert.Equal(primera.FolioReceta, segunda.FolioReceta);

        var existencias = await sender.Send(new ConsultarExistenciasQuery("010000010400"));
        Assert.Equal(180, existencias.CantidadDisponible); // 200 - 20 = 180 (no descontó 40)
    }

    [Fact]
    public async Task RecibirReceta_SinStock_EmiteValeDeDesabastoYMarcaParcialConVale()
    {
        var dbName = $"TestVale_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        // Insulina (010000415000) sembrada con stock 0 en DatabaseSeeder
        var cmd = new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-2026-VALE1",
            PacienteUuid: "11111111-1111-1111-1111-111111111111",
            MedicoPersonalUuid: "22222222-2222-2222-2222-222222222222",
            CedulaMedico: "7654321",
            CedulaTrabajoSocial: "TS-2026-009",
            NssCurp: null,
            TipoReceta: "RESURTIBLE",
            EntregasAutorizadas: 3,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas:
            [
                new PartidaRecetaItem("010000415000", "20 UI", "SUBCUTANEA", 24, 30, 2)
            ]);

        var res = await sender.Send(cmd);

        Assert.Equal(EstadoReceta.ParcialConVale, res.Estado);
        Assert.Single(res.FoliosVales);

        var detalle = await sender.Send(new ObtenerRecetaPorFolioQuery(res.FolioReceta));
        Assert.Single(detalle.Vales);
        Assert.Equal(EstadoVale.Pendiente, detalle.Vales[0].Estado);
        Assert.Equal(2, detalle.Vales[0].CantidadPendiente);
    }

    [Fact]
    public async Task RecibirReceta_DatosInvalidos_LanzaValidationExceptionEnPipelineMediatR()
    {
        var dbName = $"TestVal_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var cmdInvalido = new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-2026-ERR",
            PacienteUuid: "11111111-1111-1111-1111-111111111111",
            MedicoPersonalUuid: "22222222-2222-2222-2222-222222222222",
            CedulaMedico: "7654321",
            CedulaTrabajoSocial: null,
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: false,
            FechaEmision: DateTime.Now,
            Partidas:
            [
                new PartidaRecetaItem("INVALIDA", "500 mg", "ORAL", 8, 5, 0)
            ]);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(cmdInvalido));
    }

    [Fact]
    public async Task ValidarDerecho_CedulaValidaEInvalida_RegistraResultadoEnBDPrimaria()
    {
        var dbName = $"TestTS_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var ok = await sender.Send(new ValidarDerechoCommand("pac-uuid-1", "TS-2026-00412", null));
        Assert.True(ok.Vigente);
        Assert.Equal(ResultadoDerecho.Autorizado, ok.Resultado);

        var rech = await sender.Send(new ValidarDerechoCommand("pac-uuid-2", "INVALIDA", null));
        Assert.False(rech.Vigente);
        Assert.Equal(ResultadoDerecho.Rechazado, rech.Resultado);
    }
}
