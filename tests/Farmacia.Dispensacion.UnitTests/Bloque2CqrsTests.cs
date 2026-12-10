using System.Net;
using System.Text;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;
using Farmacia.Dispensacion.Application.Features.Despachos;
using Farmacia.Dispensacion.Application.Features.Devoluciones;
using Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;
using Farmacia.Dispensacion.Application.Features.Medicamentos.Queries.ListarMedicamentos;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.ConfirmarEntrega;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.Resurtibles;
using Farmacia.Dispensacion.Application.Features.Urgencias;
using Farmacia.Dispensacion.Application.Features.Vales;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Farmacia.Dispensacion.Infrastructure.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class Bloque2CqrsTests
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
    public async Task ClavesConPuntosYTrabajoSocial72hVsNull_SeNormalizanYValidanCorrectamente()
    {
        var dbName = $"B2NormTS_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        // 1. Consulta existencias aceptando clave con puntos de otro módulo ("010.000.0242.00" = Propofol)
        var propofol = await sender.Send(new ConsultarExistenciasQuery("010.000.0242.00"));
        Assert.Equal("010000024200", propofol.ClaveMedicamento);
        Assert.Equal(50, propofol.CantidadDisponible);

        // 2. Trabajo Social: cobertura definitiva (FechaVencimiento = null), provisional 72h vigente y provisional vencida
        var definitiva = await sender.Send(new ValidarDerechoCommand("pac-1", "TS-DEF-2026", null));
        Assert.True(definitiva.Vigente);
        Assert.Null(definitiva.FechaVencimiento);

        var provisional = await sender.Send(new ValidarDerechoCommand("pac-2", "TS-PROV-2026", null));
        Assert.True(provisional.Vigente);
        Assert.NotNull(provisional.FechaVencimiento);

        var vencida = await sender.Send(new ValidarDerechoCommand("pac-3", "TS-VENCIDA-2026", null));
        Assert.False(vencida.Vigente);
        Assert.Equal(ResultadoDerecho.Rechazado, vencida.Resultado);
    }

    [Fact]
    public async Task ConfirmarEntrega_Cdu04_DescuentaReservaYRegistraSalidaPepsIdempotente()
    {
        var dbName = $"B2Entrega_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var receta = await sender.Send(new RecibirRecetaCommand(
            ModuloOrigen: "CONSULTA_EXTERNA", // Alias completo aceptado por adaptabilidad
            FolioReferencia: "CE-ENT-001",
            PacienteUuid: "pac-ent-1",
            MedicoPersonalUuid: null, // Campo opcional nulo tolerado
            CedulaMedico: "1234567",
            CedulaTrabajoSocial: "TS-ENT-01",
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: false, // Aceptado por adaptabilidad (CE) generando observación clínica
            FechaEmision: DateTime.Now,
            Partidas: [new PartidaRecetaItem("010.000.0104.00", "500 mg", "ORAL", 8, 5, 25)]));

        Assert.Equal(EstadoReceta.ListaParaRecoger, receta.Estado);
        Assert.Contains(receta.ObservacionesClinicas, o => o.Contains("alergiasValidadasExpediente=false"));

        var entrega = await sender.Send(new ConfirmarEntregaCommand(receta.FolioReceta, "aux-uuid-1"));
        Assert.False(entrega.EsRepetida);
        Assert.Equal(EstadoReceta.Entregada, entrega.EstadoReceta);
        Assert.Equal(25, entrega.PiezasEntregadas);

        // Idempotencia si vuelven a confirmar entrega
        var repetida = await sender.Send(new ConfirmarEntregaCommand(receta.FolioReceta, "aux-uuid-1"));
        Assert.True(repetida.EsRepetida);
        Assert.Equal(EstadoReceta.Entregada, repetida.EstadoReceta);

        // Validar reducción física real de existencia (200 - 25 = 175) y movimiento SALIDA
        var stock = await sender.Send(new ConsultarExistenciasQuery("010000010400"));
        Assert.Equal(175, stock.CantidadDisponible);
        Assert.True(await readDb.MovimientosInventario.AnyAsync(m =>
            m.Referencia == receta.FolioReceta && m.TipoMovimiento == TipoMovimientoInventario.Salida && m.Cantidad == 25));
    }

    [Fact]
    public async Task Resurtibles_Cdu03_MonitoreaEntregasHastaAgotarYBloqueaExceso()
    {
        var dbName = $"B2Resurt_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var receta = await sender.Send(new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-RES-001",
            PacienteUuid: "pac-res-1",
            MedicoPersonalUuid: "med-1",
            CedulaMedico: "987654",
            CedulaTrabajoSocial: "TS-RES-01",
            NssCurp: null,
            TipoReceta: "RESURTIBLE",
            EntregasAutorizadas: 3,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas: [new PartidaRecetaItem("010000104200", "850 mg", "ORAL", 12, 30, 20)]));

        var estadoInicial = await sender.Send(new ConsultarResurtibleQuery(receta.FolioReceta));
        Assert.Equal(1, estadoInicial.EntregasRealizadas);
        Assert.Equal(2, estadoInicial.EntregasRestantes);
        Assert.False(estadoInicial.Agotada);

        var segunda = await sender.Send(new RegistrarEntregaResurtibleCommand(receta.FolioReceta, "aux-1", "ENT-2"));
        Assert.Equal(2, segunda.EntregaNumero);
        Assert.Equal(1, segunda.EntregasRestantes);
        Assert.False(segunda.Agotada);

        // Idempotencia por FolioReferenciaEntrega
        var segundaDup = await sender.Send(new RegistrarEntregaResurtibleCommand(receta.FolioReceta, "aux-1", "ENT-2"));
        Assert.True(segundaDup.EsRepetida);

        var tercera = await sender.Send(new RegistrarEntregaResurtibleCommand(receta.FolioReceta, "aux-1", "ENT-3"));
        Assert.Equal(3, tercera.EntregaNumero);
        Assert.Equal(0, tercera.EntregasRestantes);
        Assert.True(tercera.Agotada);
        Assert.Equal(EstadoReceta.Entregada, tercera.Estado);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            sender.Send(new RegistrarEntregaResurtibleCommand(receta.FolioReceta, "aux-1", "ENT-4")));
    }

    [Fact]
    public async Task CanjearVale_Cdu06_ConStockPosterior_CanjeaYCompletaReceta()
    {
        var dbName = $"B2Vale_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var writeDb = scope.ServiceProvider.GetRequiredService<IWriteDbContext>();

        // Insulina (010000415000) empieza con stock 0
        var receta = await sender.Send(new RecibirRecetaCommand(
            ModuloOrigen: "CE",
            FolioReferencia: "CE-VAL-99",
            PacienteUuid: "pac-val-1",
            MedicoPersonalUuid: "med-1",
            CedulaMedico: "445566",
            CedulaTrabajoSocial: null,
            NssCurp: null,
            TipoReceta: "ORDINARIA",
            EntregasAutorizadas: null,
            AlergiasValidadasExpediente: true,
            FechaEmision: DateTime.Now,
            Partidas: [new PartidaRecetaItem("010000415000", "20 UI", "SUBCUTANEA", 24, 30, 4)]));

        var folioVale = Assert.Single(receta.FoliosVales);

        // Intento sin stock lanza STOCK_INSUFICIENTE
        await Assert.ThrowsAsync<BusinessRuleException>(() => sender.Send(new CanjearValeCommand(folioVale)));

        // Ingresa lote nuevo de Insulina desde Almacén
        var insulina = await writeDb.Medicamentos.FirstAsync(m => m.ClaveInstitucional == "010000415000");
        var almacenCentralId = await writeDb.Almacenes.Select(a => a.AlmacenId).FirstAsync();
        var loteInsulina = new Lote
        {
            MedicamentoId = insulina.MedicamentoId,
            NumeroLote = "LOT-INS-2026N",
            FechaCaducidad = DateOnly.FromDateTime(DateTime.Today.AddMonths(12)),
            Estado = EstadoLote.Activo
        };
        writeDb.Lotes.Add(loteInsulina);
        await writeDb.SaveChangesAsync();

        writeDb.Existencias.Add(new Existencia
        {
            LoteId = loteInsulina.LoteId,
            AlmacenId = almacenCentralId,
            CantidadExistente = 10,
            CantidadReservada = 0,
            CantidadMinima = 2,
            UbicacionFisica = "Red Fría RF-01"
        });
        await writeDb.SaveChangesAsync();

        // Canjear ahora sí funciona
        var canje = await sender.Send(new CanjearValeCommand(folioVale, PersonalUuid: "aux-1"));
        Assert.False(canje.EsRepetida);
        Assert.Equal(EstadoVale.Canjeado, canje.EstadoVale);
        Assert.Equal(EstadoReceta.Entregada, canje.EstadoReceta);
        Assert.Equal(4, canje.CantidadEntregada);

        var stockRestante = await sender.Send(new ConsultarExistenciasQuery("010000415000"));
        Assert.Equal(6, stockRestante.CantidadDisponible);
    }

    [Fact]
    public async Task UrgenciasSduEspecializadosYDevoluciones_CumplenCdu07_08_27_09()
    {
        var dbName = $"B2DespDev_{Guid.NewGuid():N}";
        await using var provider = await CrearContenedorAsync(dbName);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        // 1. Catalogo FAR-1
        var catalogo = await sender.Send(new ListarMedicamentosQuery(Busqueda: "Propofol"));
        Assert.Single(catalogo);
        Assert.Equal("010000024200", catalogo[0].ClaveMedicamento);

        // 2. FAR-5 Solicitud Urgente (Epinefrina 40 -> queda en 36)
        var urg = await sender.Send(new CrearSolicitudUrgenteCommand(
            ModuloOrigen: "URG",
            FolioReferencia: "URG-2026-100",
            PacienteUuid: "pac-urg-1",
            PersonalUuid: "enf-1",
            UbicacionDestino: "SALA_CHOQUE",
            Prioridad: "URGENTE",
            Motivo: "Paro cardiorrespiratorio",
            Partidas: [new PartidaSolicitudUrgenteItem("010.000.0611.00", 4)]));

        Assert.Equal("DESPACHADO", urg.Estado);
        Assert.StartsWith("FAR-URG-", urg.FolioDespacho);

        var urgGet = await sender.Send(new ConsultarDespachoHospitalarioQuery(urg.FolioDespacho));
        Assert.Equal("URG", urgGet.ModuloOrigen);
        Assert.Equal("DESPACHADO", urgGet.Estado);

        // 3. FAR-6 Kit Quirúrgico (Propofol 50 -> reserva 5 -> disponible 45)
        var kit = await sender.Send(new CrearDespachoHospitalarioCommand(
            ModuloOrigen: "QX",
            FolioReferencia: "QX-MED-2026-001",
            PacienteUuid: "pac-qx-1",
            PersonalUuid: "med-qx-1",
            TipoDespacho: "KIT_QUIRURGICO",
            CamaOSala: "SALA-02",
            Prioridad: "NORMAL",
            AlergiasValidadasExpediente: true,
            Partidas: [new PartidaDespachoHospitalarioItem("010.000.0242.00", "200 mg", "INTRAVENOSA", null, 5)]));

        Assert.Equal("PREPARANDO", kit.Estado);
        Assert.StartsWith("FAR-DSP-", kit.FolioDespacho);

        var salida = await sender.Send(new ConfirmarSalidaDespachoCommand(kit.FolioDespacho, "enf-qx-1"));
        Assert.Equal("DESPACHADO", salida.Estado);

        // 4. FAR-8 Despacho Especializado (Imagenología: bloqueo nefrotoxicidad vs éxito)
        var bloq = await sender.Send(new CrearDespachoEspecializadoCommand(
            ModuloOrigen: "IMG",
            FolioReferencia: "IMG-BLOQ-1",
            PacienteUuid: "pac-img-1",
            PersonalUuid: "rad-1",
            TipoInsumo: "MEDIO_CONTRASTE",
            Prioridad: "URGENTE",
            ClaveMedicamento: "010.000.4122.00",
            CantidadSolicitada: 2,
            FuncionRenalValidada: false,
            Motivo: "TAC Abdomen"));

        Assert.Equal("BLOQUEADO_NEFROTOXICIDAD", bloq.Estado);

        var esp = await sender.Send(new CrearDespachoEspecializadoCommand(
            ModuloOrigen: "IMG",
            FolioReferencia: "IMG-OK-1",
            PacienteUuid: "pac-img-2",
            PersonalUuid: "rad-1",
            TipoInsumo: "MEDIO_CONTRASTE",
            Prioridad: "NORMAL",
            ClaveMedicamento: "010.000.4122.00",
            CantidadSolicitada: 2,
            FuncionRenalValidada: true,
            Motivo: "TAC Abdomen"));

        Assert.Equal("LISTO_PARA_ENTREGA", esp.Estado);
        Assert.Equal("LOT-IOH-2026A", esp.NumeroLote);

        // 5. FAR-10 Devolución íntegra reingresa Propofol (+2 -> 47 disponible) y dañada marca merma (+0)
        var devIntegra = await sender.Send(new RegistrarDevolucionCommand(
            ModuloOrigen: "QX",
            FolioReferencia: "DEV-QX-1",
            FolioDespachoOrigen: kit.FolioDespacho,
            PacienteUuid: "pac-qx-1",
            PersonalUuid: "enf-qx-1",
            Motivo: "Sobrante de cirugía sin abrir",
            Partidas: [new PartidaDevolucionItem("010.000.0242.00", "LOT-PRO-2026A", 2, true)]));

        Assert.Equal("CONCILIADA_REINGRESO", devIntegra.Estado);
        var propofolTrasReingreso = await sender.Send(new ConsultarExistenciasQuery("010000024200"));
        Assert.Equal(47, propofolTrasReingreso.CantidadDisponible);

        var devMerma = await sender.Send(new RegistrarDevolucionCommand(
            ModuloOrigen: "HOS",
            FolioReferencia: "DEV-HOS-MERMA",
            FolioDespachoOrigen: null,
            PacienteUuid: "pac-hos-1",
            PersonalUuid: "enf-hos-1",
            Motivo: "Ampolleta rota",
            Partidas: [new PartidaDevolucionItem("010.000.0242.00", "LOT-PRO-2026A", 1, false, CondicionDevolucion.Danado)]));

        Assert.Equal("CONCILIADA_MERMA", devMerma.Estado);
    }

    [Fact]
    public async Task TrabajoSocialClient_ModoHttp_ParseaContratoRealDerechohabienciaYFechaVencimiento()
    {
        var jsonVigenteDefinitivo = """
            {
              "data": {
                "type": "derechohabiencia",
                "attributes": {
                  "pacienteId": "pac-ts-001",
                  "institucion": "IMSS",
                  "numeroAfiliacion": "12345678901",
                  "estado": "Vigente",
                  "estudioSocioeconomicoId": "EST-2026-01",
                  "fechaVencimiento": null
                }
              }
            }
            """;

        var jsonProvisionalVencido = $$"""
            {
              "data": {
                "type": "derechohabiencia",
                "attributes": {
                  "pacienteId": "pac-ts-002",
                  "institucion": "IMSS-BIENESTAR",
                  "numeroAfiliacion": null,
                  "estado": "Vigente",
                  "estudioSocioeconomicoId": "EST-2026-02",
                  "fechaVencimiento": "{{DateTime.Now.AddHours(-2):yyyy-MM-ddTHH:mm:ss}}"
                }
              }
            }
            """;

        var modulos = Options.Create(new ModulosOptions
        {
            TrabajoSocial = new ModuloEndpointOptions
            {
                UrlBase = "http://localhost:5080",
                Modo = "Http"
            }
        });
        var jwt = Options.Create(new JwtOptions { Llave = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars" });
        var tokenSvc = new JwtTokenService(jwt);

        var handlerOk = new StubHandler(jsonVigenteDefinitivo);
        var clienteOk = new TrabajoSocialClient(
            new HttpClient(handlerOk),
            modulos,
            tokenSvc,
            NullLogger<TrabajoSocialClient>.Instance);

        var resOk = await clienteOk.ValidarDerechosAsync("EST-2026-01", null, "pac-ts-001");
        Assert.Equal("http://localhost:5080/api/trabajo-social/pacientes/pac-ts-001/derechohabiencia", handlerOk.UltimaUrl);
        Assert.True(resOk.ModuloDisponible);
        Assert.True(resOk.Vigente);
        Assert.Equal("IMSS", resOk.TipoCobertura);
        Assert.Equal("pac-ts-001", resOk.PacienteUuid);
        Assert.Null(resOk.FechaVencimiento);

        var handlerVencido = new StubHandler(jsonProvisionalVencido);
        var clienteVencido = new TrabajoSocialClient(
            new HttpClient(handlerVencido),
            modulos,
            tokenSvc,
            NullLogger<TrabajoSocialClient>.Instance);

        var resVencido = await clienteVencido.ValidarDerechosAsync("EST-2026-02", null, "pac-ts-002");
        Assert.Equal("http://localhost:5080/api/trabajo-social/pacientes/pac-ts-002/derechohabiencia", handlerVencido.UltimaUrl);
        Assert.False(resVencido.Vigente);
        Assert.NotNull(resVencido.FechaVencimiento);

        // Validar también consulta de cédula médica en GET /api/personal/{personalUuid}
        var jsonPersonal = """
            {
              "data": {
                "type": "personal",
                "attributes": {
                  "personalUuid": "med-uuid-01",
                  "nombreCompleto": "Dra. Ana López",
                  "cedulaProfesional": "99887766"
                }
              }
            }
            """;
        var handlerPersonal = new StubHandler(jsonPersonal);
        var clientePersonal = new TrabajoSocialClient(
            new HttpClient(handlerPersonal),
            modulos,
            tokenSvc,
            NullLogger<TrabajoSocialClient>.Instance);

        var personal = await clientePersonal.ObtenerPersonalPorUuidAsync("med-uuid-01");
        Assert.Equal("http://localhost:5080/api/personal/med-uuid-01", handlerPersonal.UltimaUrl);
        Assert.True(personal.ModuloDisponible);
        Assert.Equal("99887766", personal.CedulaProfesional);
    }

    private sealed class StubHandler(string jsonResponse) : HttpMessageHandler
    {
        public string? UltimaUrl { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            UltimaUrl = request.RequestUri?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResponse, Encoding.UTF8, "application/json")
            });
        }
    }
}
