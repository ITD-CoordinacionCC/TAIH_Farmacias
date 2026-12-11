using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.CadenaFrio;
using Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;
using Farmacia.Dispensacion.Application.Features.RecepcionLotes;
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

public sealed class AlmacenCadenaFrioRecepcionTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";
    private const string AreaFarmacia = "00000000-0000-4000-8000-000000005109";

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

    private static AlmacenClient CrearClienteHttp(ColaRespuestasHandler handler) =>
        new(
            new HttpClient(handler),
            Options.Create(new ModulosOptions
            {
                Almacen = new ModuloEndpointOptions
                {
                    UrlBase = "http://localhost:5101",
                    Modo = "Http",
                    AreaId = AreaFarmacia,
                    SolicitanteUuid = AreaFarmacia,
                    Permisos = ["almacen.solicitudes.crear", "almacen.solicitudes.seguimiento", "almacen.solicitudes.recibir"]
                }
            }),
            new JwtTokenService(Options.Create(new JwtOptions { Llave = LlaveJwtPruebas })),
            NullLogger<AlmacenClient>.Instance);

    [Theory]
    [InlineData(null, "FAR")]
    [InlineData("FARMACIA", "FARMACIA")]
    public async Task AlmacenClient_ModuloOrigen_EsFarSalvoQueSeConfigureOtro(string? configurado, string esperado)
    {
        var handler = new ColaRespuestasHandler((HttpStatusCode.Created, """{ "folio": "SOL1" }"""));
        var cliente = new AlmacenClient(
            new HttpClient(handler),
            Options.Create(new ModulosOptions
            {
                Almacen = new ModuloEndpointOptions { UrlBase = "http://localhost:5101", Modo = "Http", ModuloOrigen = configurado }
            }),
            new JwtTokenService(Options.Create(new JwtOptions { Llave = LlaveJwtPruebas })),
            NullLogger<AlmacenClient>.Instance);

        await cliente.SolicitarResurtidoAsync("010000415000", 5, "FAR-VAL-1", "NORMAL");

        using var cuerpo = JsonDocument.Parse(handler.Peticiones[0].Cuerpo!);
        Assert.Equal(esperado, cuerpo.RootElement.GetProperty("moduloOrigen").GetString());
    }

    [Fact]
    public async Task AlmacenClient_ModoHttp_SolicitudesInsumos_CuerpoPlanoTokenConPermisosYReintento401()
    {
        var handler = new ColaRespuestasHandler(
            (HttpStatusCode.Unauthorized, null),
            (HttpStatusCode.Created, """{ "id": "6f9b1c3e-2d4a-4e5f-9a1b-0c2d3e4f5a6b", "folio": "SOL6F9B1C3E2D4A4E5F9" }"""),
            (HttpStatusCode.OK, """{ "data": { "type": "requisicion", "attributes": { "folio": "SOL6F9B1C3E2D4A4E5F9" } } }"""),
            (HttpStatusCode.InternalServerError, null),
            (HttpStatusCode.UnprocessableEntity, """{ "observacion": "Área no habilitada" }"""));
        var cliente = CrearClienteHttp(handler);

        // 401 -> token nuevo y un solo reintento; 201 con cuerpo plano {id, folio}
        var creada = await cliente.SolicitarResurtidoAsync("010000415000", 50, "FAR-VAL-261210-AAAA0001", PrioridadUrgente.Stat);
        Assert.True(creada.ModuloDisponible);
        Assert.Equal("RECIBIDA", creada.Estado);
        Assert.Equal("SOL6F9B1C3E2D4A4E5F9", creada.FolioRequisicion);
        Assert.Equal(2, handler.Peticiones.Count);

        var peticion = handler.Peticiones[1];
        Assert.Equal(HttpMethod.Post, peticion.Metodo);
        Assert.Equal("http://localhost:5101/api/solicitudes-insumos", peticion.Url);
        using (var cuerpo = JsonDocument.Parse(peticion.Cuerpo!))
        {
            var raiz = cuerpo.RootElement;
            Assert.False(raiz.TryGetProperty("data", out _)); // Almacén recibe JSON plano
            Assert.True(Guid.TryParse(raiz.GetProperty("borradorId").GetString(), out _));
            Assert.Equal(AreaFarmacia, raiz.GetProperty("areaSolicitanteId").GetString());
            Assert.Equal("FAR", raiz.GetProperty("moduloOrigen").GetString());
            Assert.Equal("URGENTE", raiz.GetProperty("prioridad").GetString());
            Assert.Equal("010000415000", raiz.GetProperty("partidas")[0].GetProperty("clave").GetString());
            Assert.Equal(50m, raiz.GetProperty("partidas")[0].GetProperty("cantidad").GetDecimal());
        }

        using (var claims = LeerPayloadJwt(peticion.Token!))
        {
            Assert.Equal(AreaFarmacia, claims.RootElement.GetProperty("sub").GetString());
            Assert.Equal(AreaFarmacia, claims.RootElement.GetProperty("area_id").GetString());
            Assert.Equal("SERVICIO", claims.RootElement.GetProperty("rol").GetString());
            var permisos = claims.RootElement.GetProperty("permiso").EnumerateArray().Select(p => p.GetString()).ToList();
            Assert.Contains("almacen.solicitudes.crear", permisos);
            Assert.Contains("almacen.solicitudes.recibir", permisos);
        }

        // Reintento del mismo pedido: mismo borradorId (Almacén responde 200 con el folio previo)
        var repetida = await cliente.SolicitarResurtidoAsync("010000415000", 50, "FAR-VAL-261210-AAAA0001", PrioridadUrgente.Stat);
        Assert.Equal("SOL6F9B1C3E2D4A4E5F9", repetida.FolioRequisicion);
        Assert.Equal(LeerBorradorId(handler.Peticiones[1]), LeerBorradorId(handler.Peticiones[2]));

        var caido = await cliente.SolicitarResurtidoAsync("010000415000", 10, "FAR-VAL-261210-AAAA0002", PrioridadUrgente.Normal);
        Assert.False(caido.ModuloDisponible);
        Assert.Equal("PENDIENTE", caido.Estado);
        Assert.Equal("NORMAL", JsonDocument.Parse(handler.Peticiones[3].Cuerpo!).RootElement.GetProperty("prioridad").GetString());

        var rechazada = await cliente.SolicitarResurtidoAsync("010000415000", 10, "FAR-VAL-261210-AAAA0003", PrioridadUrgente.Normal);
        Assert.True(rechazada.ModuloDisponible);
        Assert.Equal("RECHAZADA", rechazada.Estado);
        Assert.Null(rechazada.FolioRequisicion);
    }

    [Fact]
    public async Task AlmacenClient_ModoHttp_SeguimientoComprobanteYAcuse_ParseanRutasPublicadas()
    {
        var partidaId = Guid.NewGuid().ToString();
        var handler = new ColaRespuestasHandler(
            (HttpStatusCode.OK, """
                { "folio": "SOL1", "estado": "SURTIDA_PARCIAL", "partidas": [],
                  "comprobantes": [ { "folio": "SAL-1", "despachadoEn": "2026-12-10T10:00:00Z", "recibidoEn": null } ] }
                """),
            (HttpStatusCode.OK, $$"""
                { "folioSolicitud": "SOL1", "folioSalida": "SAL-1",
                  "partidas": [ { "partidaSalidaId": "{{partidaId}}", "clave": "010000415000", "lote": "LOT-INS-1", "ubicacion": "A-1", "cantidad": 10.00 } ] }
                """),
            (HttpStatusCode.NotFound, null),
            (HttpStatusCode.OK, """{ "folioSalida": "SAL-1", "recibidoEn": "2026-12-10T11:00:00", "aceptada": 9, "rechazada": 1 }"""),
            (HttpStatusCode.Conflict, """{ "mensaje": "Acuse distinto al registrado" }"""),
            (HttpStatusCode.ServiceUnavailable, null));
        var cliente = CrearClienteHttp(handler);

        var seguimiento = await cliente.ConsultarSeguimientoAsync("SOL1");
        Assert.Equal("http://localhost:5101/api/solicitudes-insumos/SOL1/seguimiento", handler.Peticiones[0].Url);
        Assert.True(seguimiento.Encontrada);
        Assert.Equal("SURTIDA_PARCIAL", seguimiento.Estado);
        Assert.Equal(["SAL-1"], seguimiento.FoliosSalida);

        var comprobante = await cliente.ObtenerComprobanteAsync("SOL1", "SAL-1");
        Assert.Equal("http://localhost:5101/api/solicitudes-insumos/SOL1/comprobantes/SAL-1", handler.Peticiones[1].Url);
        Assert.Equal(DisponibilidadRemision.Disponible, comprobante.Disponibilidad);
        var linea = Assert.Single(comprobante.Partidas);
        Assert.Equal(partidaId, linea.PartidaSalidaId);
        Assert.Equal("LOT-INS-1", linea.Lote);
        Assert.Equal(10m, linea.Cantidad);

        var ajena = await cliente.ObtenerComprobanteAsync("SOL1", "SAL-9");
        Assert.Equal(DisponibilidadRemision.NoEncontrado, ajena.Disponibilidad);

        var acuse = await cliente.ConfirmarAcuseAsync("SAL-1", [new PartidaAcuseAlmacen(partidaId, 9, 1, "Empaque dañado")]);
        Assert.Equal(EstadoAcuseAlmacen.Enviado, acuse.Estado);
        Assert.Equal("http://localhost:5101/api/salidas/SAL-1/acuse", handler.Peticiones[3].Url);
        using (var cuerpo = JsonDocument.Parse(handler.Peticiones[3].Cuerpo!))
        {
            var p = cuerpo.RootElement.GetProperty("partidas")[0];
            Assert.Equal(partidaId, p.GetProperty("partidaSalidaId").GetString());
            Assert.Equal(9m, p.GetProperty("aceptada").GetDecimal());
            Assert.Equal(1m, p.GetProperty("rechazada").GetDecimal());
            Assert.Equal("Empaque dañado", p.GetProperty("motivo").GetString());
        }

        Assert.Equal(EstadoAcuseAlmacen.Rechazado, (await cliente.ConfirmarAcuseAsync("SAL-1", [new PartidaAcuseAlmacen(partidaId, 10, 0, null)])).Estado);
        Assert.Equal(EstadoAcuseAlmacen.Pendiente, (await cliente.ConfirmarAcuseAsync("SAL-1", [new PartidaAcuseAlmacen(partidaId, 10, 0, null)])).Estado);

        // Almacén sin conexión: la remisión queda "no disponible" y el caso de uso sigue con verificación física
        var sinConexion = new ColaRespuestasHandler();
        var remisionCaida = await CrearClienteHttp(sinConexion).ObtenerComprobanteAsync("SOL1", "SAL-1");
        Assert.Equal(DisponibilidadRemision.NoDisponible, remisionCaida.Disponibilidad);
    }

    [Fact]
    public async Task RecepcionLotes_Cdu26_IngresaAceptadasLevantaActaYEsIdempotente()
    {
        await using var provider = await CrearContenedorAsync($"Rcp_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var comando = new RecibirLotesCommand(
            "SOL-2026-0001",
            "SAL-2026-0001",
            "aux-uuid-01",
            [
                // Insulina (red fría) a 5 °C: se acepta
                new PartidaRecepcionItem(Guid.NewGuid().ToString(), "010.000.4150.00", "LOT-INS-2026X", hoy.AddMonths(12), hoy.AddMonths(-1), 30, true, true, 5.0m),
                // Albúmina (red fría) a 12 °C: excursión térmica
                new PartidaRecepcionItem(Guid.NewGuid().ToString(), "010000382000", "LOT-ALB-2026Z", hoy.AddMonths(9), null, 10, true, true, 12.0m),
                // Paracetamol caducado
                new PartidaRecepcionItem(Guid.NewGuid().ToString(), "010000010400", "LOT-PAR-OLD", hoy.AddDays(-1), null, 40, true, true, null),
                // Metformina con empaque dañado y sin registro sanitario vigente
                new PartidaRecepcionItem(null, "010000104200", "LOT-MET-NEW", hoy.AddMonths(20), null, 25, false, false, null)
            ]);

        var recepcion = await sender.Send(comando);
        Assert.False(recepcion.EsRepetida);
        Assert.StartsWith("FAR-RCP-", recepcion.FolioRecepcion);
        Assert.Equal(EstadoRecepcion.AceptadaParcial, recepcion.Estado);
        Assert.StartsWith("FAR-RCH-", recepcion.FolioActaRechazo);
        Assert.Equal(EstadoAcuseAlmacen.Enviado, recepcion.AcuseAlmacen); // Almacén en modo simulado

        Assert.Equal(EstadoRecepcion.Aceptada, recepcion.Partidas[0].Estado);
        Assert.Contains("EXCURSION_TERMICA", recepcion.Partidas[1].MotivoRechazo);
        Assert.Contains("CADUCADO", recepcion.Partidas[2].MotivoRechazo);
        Assert.Contains("EMPAQUE_DANADO", recepcion.Partidas[3].MotivoRechazo);
        Assert.Contains("REGISTRO_SANITARIO_NO_VIGENTE", recepcion.Partidas[3].MotivoRechazo);

        // El lote aceptado entra al inventario activo con su temperatura de arribo y movimiento ENTRADA
        var lote = await readDb.Lotes.SingleAsync(l => l.NumeroLote == "LOT-INS-2026X");
        Assert.Equal(EstadoLote.Activo, lote.Estado);
        Assert.Equal(5.00m, lote.TemperaturaArriboC);
        var existencia = await readDb.Existencias.SingleAsync(e => e.LoteId == lote.LoteId);
        Assert.Equal(30, existencia.CantidadExistente);
        Assert.Equal("Red Fría - Recepción", existencia.UbicacionFisica);
        Assert.True(await readDb.MovimientosInventario.AnyAsync(m =>
            m.LoteId == lote.LoteId && m.TipoMovimiento == TipoMovimientoInventario.Entrada && m.Referencia == recepcion.FolioRecepcion));
        Assert.False(await readDb.Lotes.AnyAsync(l => l.NumeroLote == "LOT-ALB-2026Z" || l.NumeroLote == "LOT-PAR-OLD"));

        var insulina = await sender.Send(new ConsultarExistenciasQuery("010000415000"));
        Assert.Equal(30, insulina.CantidadDisponible);

        // Acta de rechazo técnico y registro de la recepción con acuse
        Assert.True(await readDb.BitacoraIntermodular.AnyAsync(b =>
            b.TipoOperacion == TipoOperacionBitacora.ActaRechazoTecnico && b.ReferenciaId == recepcion.FolioActaRechazo));
        var registro = await readDb.BitacoraIntermodular.SingleAsync(b => b.TipoOperacion == TipoOperacionBitacora.RecepcionLotes);
        Assert.True(registro.Acuse);

        // La misma salida no se ingresa dos veces
        var repetida = await sender.Send(comando);
        Assert.True(repetida.EsRepetida);
        Assert.Equal(recepcion.FolioRecepcion, repetida.FolioRecepcion);
        Assert.Equal(30, (await readDb.Existencias.SingleAsync(e => e.LoteId == lote.LoteId)).CantidadExistente);

        var consulta = await sender.Send(new ConsultarRecepcionLotesQuery(recepcion.FolioRecepcion));
        Assert.Equal(recepcion.FolioActaRechazo, consulta.FolioActaRechazo);
        Assert.Equal(4, consulta.Partidas.Count);

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(comando with
        {
            FolioSalida = "SAL-2026-0002",
            Partidas = [new PartidaRecepcionItem("no-es-uuid", "010000415000", "L-1", hoy.AddMonths(3), null, 1, true, true, 4m)]
        }));
    }

    [Fact]
    public async Task RecepcionLotes_ConRemisionDeAlmacen_CruzaDatosYReintentaAcusePendiente()
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var lineaInsulina = Guid.NewGuid().ToString();
        var lineaMetformina = Guid.NewGuid().ToString();
        var almacen = new AlmacenFalso(new ComprobanteSalidaAlmacenResult(
            "SOL-77",
            "SAL-77",
            [
                new PartidaComprobanteAlmacen(lineaInsulina, "010000415000", "LOT-INS-A", 10m),
                new PartidaComprobanteAlmacen(lineaMetformina, "010000104200", "LOT-MET-2026B", 20m)
            ],
            DisponibilidadRemision.Disponible));
        almacen.EstadosAcuse.Enqueue(EstadoAcuseAlmacen.Pendiente);
        almacen.EstadosAcuse.Enqueue(EstadoAcuseAlmacen.Enviado);

        await using var provider = await CrearContenedorAsync($"RcpHttp_{Guid.NewGuid():N}", almacen);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var comando = new RecibirLotesCommand(
            "SOL-77",
            "SAL-77",
            "aux-uuid-02",
            [
                // Sin partidaSalidaId: se identifica en la remisión por clave y lote
                new PartidaRecepcionItem(null, "010000415000", "LOT-INS-A", hoy.AddMonths(10), null, 10, true, true, 4.2m),
                // Llegaron 15 piezas cuando la remisión dice 20
                new PartidaRecepcionItem(lineaMetformina, "010000104200", "LOT-MET-2026B", hoy.AddMonths(18), null, 15, true, true, null)
            ]);

        var recepcion = await sender.Send(comando);
        Assert.Equal(EstadoRecepcion.AceptadaParcial, recepcion.Estado);
        Assert.Contains("CANTIDAD_NO_COINCIDE_REMISION", recepcion.Partidas[1].MotivoRechazo);
        Assert.Equal(EstadoAcuseAlmacen.Pendiente, recepcion.AcuseAlmacen);

        var acuse = Assert.Single(almacen.Acuses);
        Assert.Equal("SAL-77", acuse.FolioSalida);
        Assert.Contains(acuse.Partidas, p => p.PartidaSalidaId == lineaInsulina && p.Aceptada == 10 && p.Rechazada == 0);
        Assert.Contains(acuse.Partidas, p => p.PartidaSalidaId == lineaMetformina && p.Aceptada == 0 && p.Rechazada == 20
                                             && p.Motivo!.Contains("CANTIDAD_NO_COINCIDE_REMISION"));

        // Al repetir la recepción se reintenta el acuse que quedó PENDIENTE
        var repetida = await sender.Send(comando);
        Assert.True(repetida.EsRepetida);
        Assert.Equal(EstadoAcuseAlmacen.Enviado, repetida.AcuseAlmacen);
        Assert.Equal(2, almacen.Acuses.Count);

        // Almacén no reconoce la salida: 404 propio de Farmacia
        almacen.Comprobante = almacen.Comprobante with { Partidas = [], Disponibilidad = DisponibilidadRemision.NoEncontrado };
        var error = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(comando with { FolioSalida = "SAL-AJENA" }));
        Assert.Equal("REMISION_NO_ENCONTRADA", error.Code);
    }

    [Fact]
    public async Task CadenaFrio_Cdu17_RegistraLecturasDisparaAlarmaYConservaHistorial()
    {
        await using var provider = await CrearContenedorAsync($"Frio_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        var normal = await sender.Send(new RegistrarLecturaFrioCommand(
            "Farmacia Central", "RF-02", 4.5m, 45m, DateTime.Now.AddHours(-2), "aux-uuid-01", null));
        Assert.Equal(EstadoLecturaFrio.EnRango, normal.Estado);
        Assert.False(normal.Alerta);
        Assert.Empty(normal.LotesEnRiesgo);

        var excursion = await sender.Send(new RegistrarLecturaFrioCommand(
            "farmacia central", "RF-02", 11.3m, null, null, null, "Puerta abierta"));
        Assert.Equal(EstadoLecturaFrio.ExcursionTermica, excursion.Estado);
        Assert.True(excursion.Alerta);
        Assert.Equal(2.0m, excursion.RangoMinimo);
        Assert.Equal(8.0m, excursion.RangoMaximo);
        var enRiesgo = Assert.Single(excursion.LotesEnRiesgo);
        Assert.Equal("LOT-ALB-2026A", enRiesgo.NumeroLote); // Albúmina en "Red Fría RF-02"

        var alerta = await readDb.BitacoraIntermodular.SingleAsync(b => b.TipoOperacion == TipoOperacionBitacora.AlertaCadenaFrio);
        Assert.False(alerta.Acuse);

        var historial = await sender.Send(new ConsultarLecturasFrioQuery("Farmacia Central", null, null, false));
        Assert.Equal(2, historial.Count);
        Assert.Equal(EstadoLecturaFrio.ExcursionTermica, historial[0].Estado); // más reciente primero

        var soloAlertas = await sender.Send(new ConsultarLecturasFrioQuery(null, DateTime.Now.AddDays(-1), DateTime.Now.AddMinutes(1), true));
        Assert.Equal(11.3m, Assert.Single(soloAlertas).Temperatura);

        var sinAlmacen = await Assert.ThrowsAsync<NotFoundException>(() =>
            sender.Send(new RegistrarLecturaFrioCommand("Bodega X", null, 5m, null, null, null, null)));
        Assert.Equal("ALMACEN_NO_ENCONTRADO", sinAlmacen.Code);
        await Assert.ThrowsAsync<ValidationException>(() =>
            sender.Send(new RegistrarLecturaFrioCommand("Farmacia Central", null, 200m, null, null, null, null)));
    }

    [Fact]
    public async Task EndpointsCadenaFrioYRecepcion_CumplenFormatoContratoYRoles()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiRcp_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado"
                });
            });
        });

        var client = factory.CreateClient();
        var tokenAuxiliar = await ObtenerTokenAsync(client, RolesFarmacia.Auxiliar);
        var tokenFarmaceutico = await ObtenerTokenAsync(client, RolesFarmacia.Farmaceutico);

        var lectura = await EnviarAsync(client, HttpMethod.Post, "/api/cadena-frio/lecturas", tokenAuxiliar, new
        {
            data = new { type = "lecturaCadenaFrio", attributes = new { almacen = "Farmacia Central", origenSensor = "RF-02", temperatura = 9.1m } }
        });
        Assert.Equal(HttpStatusCode.Created, lectura.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await lectura.Content.ReadAsStreamAsync()))
        {
            var attrs = json.RootElement.GetProperty("data").GetProperty("attributes");
            Assert.Equal("EXCURSION_TERMICA", attrs.GetProperty("estado").GetString());
            Assert.DoesNotContain("Z", attrs.GetProperty("fechaHora").GetString());
        }

        var historial = await EnviarAsync(client, HttpMethod.Get, "/api/cadena-frio/lecturas?soloAlertas=true", tokenAuxiliar);
        Assert.Equal(HttpStatusCode.OK, historial.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await historial.Content.ReadAsStreamAsync()))
        {
            Assert.Equal("lecturasCadenaFrio", json.RootElement.GetProperty("data").GetProperty("type").GetString());
            Assert.Equal(1, json.RootElement.GetProperty("data").GetProperty("attributes").GetArrayLength());
        }

        var recepcionBody = new
        {
            data = new
            {
                type = "recepcionLotes",
                attributes = new
                {
                    folioSolicitud = "SOL-API-1",
                    folioSalida = "SAL-API-1",
                    personalUuid = "aux-uuid-03",
                    partidas = new[]
                    {
                        new
                        {
                            partidaSalidaId = Guid.NewGuid().ToString(),
                            claveMedicamento = "010.000.0104.00",
                            numeroLote = "LOT-PAR-API",
                            fechaCaducidad = DateTime.Today.AddMonths(14).ToString("yyyy-MM-dd"),
                            fechaFabricacion = (string?)null,
                            cantidad = 12,
                            empaqueIntegro = true,
                            registroSanitarioVigente = true,
                            temperaturaArriboC = (decimal?)null
                        }
                    }
                }
            }
        };

        var prohibido = await EnviarAsync(client, HttpMethod.Post, "/api/recepciones-lotes", tokenFarmaceutico, recepcionBody);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        var creada = await EnviarAsync(client, HttpMethod.Post, "/api/recepciones-lotes", tokenAuxiliar, recepcionBody);
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        string folio;
        using (var json = await JsonDocument.ParseAsync(await creada.Content.ReadAsStreamAsync()))
        {
            var attrs = json.RootElement.GetProperty("data").GetProperty("attributes");
            folio = attrs.GetProperty("folioRecepcion").GetString()!;
            Assert.Equal("ACEPTADA", attrs.GetProperty("estado").GetString());
            Assert.Equal(JsonValueKind.Null, attrs.GetProperty("folioActaRechazo").ValueKind);
            Assert.False(attrs.TryGetProperty("esRepetida", out _));
        }

        var repetida = await EnviarAsync(client, HttpMethod.Post, "/api/recepciones-lotes", tokenAuxiliar, recepcionBody);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);

        var consulta = await EnviarAsync(client, HttpMethod.Get, $"/api/recepciones-lotes/{folio}", tokenAuxiliar);
        Assert.Equal(HttpStatusCode.OK, consulta.StatusCode);

        var inexistente = await EnviarAsync(client, HttpMethod.Get, "/api/recepciones-lotes/FAR-RCP-000000-NOEXISTE", tokenAuxiliar);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    private static Guid LeerBorradorId(PeticionRegistrada peticion) =>
        Guid.Parse(JsonDocument.Parse(peticion.Cuerpo!).RootElement.GetProperty("borradorId").GetString()!);

    private static JsonDocument LeerPayloadJwt(string token)
    {
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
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

    private sealed record PeticionRegistrada(HttpMethod Metodo, string Url, string? Cuerpo, string? Token);

    /// <summary>
    /// Responde en orden las respuestas configuradas; sin respuestas pendientes simula que Almacén no tiene conexión.
    /// </summary>
    private sealed class ColaRespuestasHandler(params (HttpStatusCode Status, string? Json)[] respuestas) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string? Json)> _respuestas = new(respuestas);

        public List<PeticionRegistrada> Peticiones { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Peticiones.Add(new PeticionRegistrada(request.Method, request.RequestUri!.ToString(), cuerpo, request.Headers.Authorization?.Parameter));

            if (!_respuestas.TryDequeue(out var respuesta))
            {
                throw new HttpRequestException("Sin conexión con Almacén (simulado en prueba).");
            }

            var mensaje = new HttpResponseMessage(respuesta.Status);
            if (respuesta.Json is not null)
            {
                mensaje.Content = new StringContent(respuesta.Json, Encoding.UTF8, "application/json");
            }

            return mensaje;
        }
    }

    /// <summary>
    /// Almacén con remisión fija y estados de acuse configurables para probar la recepción con datos de Almacén.
    /// </summary>
    private sealed class AlmacenFalso(ComprobanteSalidaAlmacenResult comprobante) : IAlmacenClient
    {
        public ComprobanteSalidaAlmacenResult Comprobante { get; set; } = comprobante;

        public Queue<string> EstadosAcuse { get; } = new();

        public List<(string FolioSalida, IReadOnlyList<PartidaAcuseAlmacen> Partidas)> Acuses { get; } = [];

        public Task<ResurtidoAlmacenResult> SolicitarResurtidoAsync(
            string claveMedicamento, int cantidadSolicitada, string folioReferencia, string prioridad, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ResurtidoAlmacenResult("SOL-FALSO", "RECIBIDA", true));

        public Task<SeguimientoSolicitudAlmacenResult> ConsultarSeguimientoAsync(string folioSolicitud, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SeguimientoSolicitudAlmacenResult(folioSolicitud, "SURTIDA", [Comprobante.FolioSalida], true, true));

        public Task<ComprobanteSalidaAlmacenResult> ObtenerComprobanteAsync(string folioSolicitud, string folioSalida, CancellationToken cancellationToken = default) =>
            Task.FromResult(Comprobante);

        public Task<AcuseAlmacenResult> ConfirmarAcuseAsync(string folioSalida, IReadOnlyList<PartidaAcuseAlmacen> partidas, CancellationToken cancellationToken = default)
        {
            Acuses.Add((folioSalida, partidas));
            var estado = EstadosAcuse.TryDequeue(out var e) ? e : EstadoAcuseAlmacen.Enviado;
            return Task.FromResult(new AcuseAlmacenResult(estado, estado != EstadoAcuseAlmacen.Pendiente));
        }
    }
}
