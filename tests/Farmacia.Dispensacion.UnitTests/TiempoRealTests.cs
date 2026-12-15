using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>Avisos en tiempo real: hub /hubs/eventos y publicación de la bitácora al guardar.</summary>
public sealed class TiempoRealTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";

    private static WebApplicationFactory<Program> CrearFactory(string superficie = "Interna") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Api:Superficie"] = superficie,
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"TiempoReal_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

    [Fact]
    public async Task SuperficieIntermodular_BloqueaHubEventosCon404()
    {
        await using var factory = CrearFactory("Intermodular");
        var client = factory.CreateClient();
        var token = await ObtenerTokenAsync(client, RolesFarmacia.Servicio);

        var negotiate = await client.PostAsync($"/hubs/eventos/negotiate?negotiateVersion=1&access_token={token}", null);
        Assert.Equal(HttpStatusCode.NotFound, negotiate.StatusCode);

        using var req = new HttpRequestMessage(HttpMethod.Get, $"/hubs/eventos?access_token={token}");
        var stream = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.NotFound, stream.StatusCode);
    }

    [Fact]
    public async Task Hub_SinToken_Rechaza401()
    {
        await using var factory = CrearFactory();
        var client = factory.CreateClient();

        var resp = await client.PostAsync("/hubs/eventos/negotiate?negotiateVersion=1", null);

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Hub_AceptaTokenEnQuery_ComoLoMandaElNavegadorPorWebSocket()
    {
        await using var factory = CrearFactory();
        var client = factory.CreateClient();
        var token = await ObtenerTokenAsync(client, RolesFarmacia.Servicio);

        var resp = await client.PostAsync($"/hubs/eventos/negotiate?negotiateVersion=1&access_token={token}", null);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task TokenEnQuery_FueraDeLosHubs_NoAutentica()
    {
        await using var factory = CrearFactory();
        var client = factory.CreateClient();
        var token = await ObtenerTokenAsync(client, RolesFarmacia.Auxiliar);

        var resp = await client.GetAsync($"/api/existencias?claveMedicamento=010000104200&access_token={token}");

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task BloqueoDeLote_PublicaEventoEnElHub_SinDetalleClinico()
    {
        await using var factory = CrearFactory();
        var client = factory.CreateClient();
        var servicio = await ObtenerTokenAsync(client, RolesFarmacia.Servicio);
        var supervisor = await ObtenerTokenAsync(client, RolesFarmacia.Supervisor);

        await using var conexion = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "hubs/eventos"), opciones =>
            {
                opciones.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                opciones.Transports = HttpTransportType.LongPolling;
                opciones.AccessTokenProvider = () => Task.FromResult<string?>(servicio);
            })
            .Build();

        var recibido = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        conexion.On<JsonElement>("evento", evento =>
        {
            if (evento.GetProperty("tipoOperacion").GetString() == TipoOperacionBitacora.BloqueoLote)
            {
                recibido.TrySetResult(evento);
            }
        });
        await conexion.StartAsync();

        var cuerpo = JsonSerializer.Serialize(new
        {
            data = new
            {
                type = "bloqueoLote",
                attributes = new
                {
                    claveMedicamento = "010.000.0611.00",
                    numeroLote = "LOT-EPI-2026A",
                    accion = "BLOQUEAR",
                    motivo = "Alerta sanitaria",
                    folioAlertaSanitaria = "COFEPRIS-2026-300",
                    personalUuid = "sup-uuid-01"
                }
            }
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/lotes/bloqueos")
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supervisor);
        Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(req)).StatusCode);

        var evento = await recibido.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("FAR", evento.GetProperty("moduloOrigen").GetString());
        Assert.True(evento.GetProperty("bitacoraId").GetInt64() > 0);
        Assert.False(evento.TryGetProperty("detalle", out _));
    }

    [Fact]
    public async Task Interceptor_PublicaSoloLoQueSeGuardo()
    {
        var nombreBase = $"Interceptor_{Guid.NewGuid():N}";
        var notificador = new NotificadorDePrueba();

        await using (var db = CrearContexto(nombreBase, notificador))
        {
            db.BitacoraIntermodular.Add(new BitacoraIntermodular
            {
                BitacoraId = 7, ModuloOrigen = "FAR", ModuloDestino = "CE", TipoOperacion = TipoOperacionBitacora.ValesDisponiblesCanje,
                ReferenciaId = "REQ-1"
            });
            await db.SaveChangesAsync();
        }

        var publicado = Assert.Single(notificador.Eventos);
        Assert.Equal(7, publicado.BitacoraId);
        Assert.Equal("REQ-1", publicado.ReferenciaId);

        // Mismo id: el guardado falla y no se publica nada.
        await using (var db = CrearContexto(nombreBase, notificador))
        {
            db.BitacoraIntermodular.Add(new BitacoraIntermodular
            {
                BitacoraId = 7, ModuloOrigen = "FAR", ModuloDestino = "CE", TipoOperacion = TipoOperacionBitacora.BajaTecnica
            });
            await Assert.ThrowsAnyAsync<Exception>(() => db.SaveChangesAsync());
        }

        Assert.Single(notificador.Eventos);
    }

    [Fact]
    public async Task Interceptor_SiElNotificadorFalla_LaOperacionQuedaGuardada()
    {
        var nombreBase = $"InterceptorFalla_{Guid.NewGuid():N}";

        await using (var db = CrearContexto(nombreBase, new NotificadorQueFalla()))
        {
            db.BitacoraIntermodular.Add(new BitacoraIntermodular
            {
                ModuloOrigen = "FAR", ModuloDestino = "ALM", TipoOperacion = TipoOperacionBitacora.ReporteCaducidades
            });
            Assert.Equal(1, await db.SaveChangesAsync());
        }

        await using var lectura = CrearContexto(nombreBase, new NotificadorDePrueba());
        Assert.Equal(1, await lectura.BitacoraIntermodular.CountAsync());
    }

    [Fact]
    public async Task Interceptor_DentroDeTransaccion_EsperaAlCommit()
    {
        var notificador = new NotificadorDePrueba();
        await using var conexion = new SqliteConnection("DataSource=:memory:");
        await conexion.OpenAsync();
        await using var db = CrearContextoRelacional(conexion, notificador);

        await using (var transaccion = await db.Database.BeginTransactionAsync())
        {
            db.Bitacora.Add(new BitacoraIntermodular
            {
                ModuloOrigen = "FAR", ModuloDestino = "ALM", TipoOperacion = TipoOperacionBitacora.BloqueoLote, ReferenciaId = "L-1"
            });
            await db.SaveChangesAsync();
            Assert.Empty(notificador.Eventos);

            await transaccion.CommitAsync();
        }

        var evento = Assert.Single(notificador.Eventos);
        Assert.True(evento.BitacoraId > 0);
        Assert.Equal("L-1", evento.ReferenciaId);
    }

    [Fact]
    public async Task Interceptor_DentroDeTransaccion_SiHayRollbackNoPublica()
    {
        var notificador = new NotificadorDePrueba();
        await using var conexion = new SqliteConnection("DataSource=:memory:");
        await conexion.OpenAsync();
        await using var db = CrearContextoRelacional(conexion, notificador);

        await using (var transaccion = await db.Database.BeginTransactionAsync())
        {
            db.Bitacora.Add(new BitacoraIntermodular
            {
                ModuloOrigen = "FAR", ModuloDestino = "ALM", TipoOperacion = TipoOperacionBitacora.BloqueoLote
            });
            await db.SaveChangesAsync();
            await transaccion.RollbackAsync();
        }

        Assert.Empty(notificador.Eventos);

        // Un guardado posterior sin transacción publica solo lo suyo, no lo revertido.
        db.ChangeTracker.Clear();
        db.Bitacora.Add(new BitacoraIntermodular
        {
            ModuloOrigen = "FAR", ModuloDestino = "CE", TipoOperacion = TipoOperacionBitacora.ValesDisponiblesCanje
        });
        await db.SaveChangesAsync();
        Assert.Equal(TipoOperacionBitacora.ValesDisponiblesCanje, Assert.Single(notificador.Eventos).TipoOperacion);
    }

    private static ContextoBitacora CrearContextoRelacional(SqliteConnection conexion, INotificadorEventos notificador)
    {
        var db = new ContextoBitacora(new DbContextOptionsBuilder<ContextoBitacora>()
            .UseSqlite(conexion)
            .AddInterceptors(new PublicarBitacoraInterceptor(notificador, NullLogger<PublicarBitacoraInterceptor>.Instance))
            .Options);
        db.Database.EnsureCreated();
        return db;
    }

    /// <summary>Contexto mínimo sobre SQLite: InMemory no tiene transacciones y aquí se prueba COMMIT/ROLLBACK.</summary>
    private sealed class ContextoBitacora(DbContextOptions<ContextoBitacora> opciones) : DbContext(opciones)
    {
        public DbSet<BitacoraIntermodular> Bitacora => Set<BitacoraIntermodular>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<BitacoraIntermodular>().HasKey(b => b.BitacoraId);
    }

    private static FarmaciaWriteDbContext CrearContexto(string nombreBase, INotificadorEventos notificador) =>
        new(new DbContextOptionsBuilder<FarmaciaWriteDbContext>()
            .UseInMemoryDatabase(nombreBase)
            .AddInterceptors(new PublicarBitacoraInterceptor(notificador, NullLogger<PublicarBitacoraInterceptor>.Instance))
            .Options);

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

    private sealed class NotificadorDePrueba : INotificadorEventos
    {
        public List<EventoFarmacia> Eventos { get; } = [];

        public Task PublicarAsync(IReadOnlyList<EventoFarmacia> eventos, CancellationToken cancellationToken = default)
        {
            Eventos.AddRange(eventos);
            return Task.CompletedTask;
        }
    }

    private sealed class NotificadorQueFalla : INotificadorEventos
    {
        public Task PublicarAsync(IReadOnlyList<EventoFarmacia> eventos, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Hub caído");
    }
}
