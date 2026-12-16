using System.Diagnostics;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.Api.Salud;

/// <summary>Estados posibles de un servicio en el panel de disponibilidad.</summary>
public static class EstadoServicio
{
    public const string Disponible = "DISPONIBLE";
    public const string SinRespuesta = "SIN_RESPUESTA";
    public const string Simulado = "SIMULADO";
}

/// <summary>Si el servicio es parte de Farmacia o de otro módulo del hospital.</summary>
public static class TipoServicio
{
    public const string Propio = "PROPIO";
    public const string Externo = "EXTERNO";
}

/// <summary>Resultado de la última revisión de un servicio. No lleva URLs ni secretos.</summary>
public sealed record ServicioRevisado(
    string Clave,
    string Nombre,
    string Tipo,
    string Estado,
    long? LatenciaMs,
    DateTimeOffset RevisadoEn,
    string Detalle);

/// <summary>
/// Revisa la disponibilidad de las dos bases de datos de Farmacia y de los módulos de los que depende
/// (Seguridad, Almacén, Expediente y Trabajo Social). Guarda la última revisión para que el panel responda al instante.
/// </summary>
public sealed class MonitorServicios(
    IServiceScopeFactory scopes,
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ModulosOptions> modulos,
    IConfiguration configuration,
    TimeProvider reloj,
    ILogger<MonitorServicios> logger)
{
    public const string ClienteHttp = "monitor-servicios";
    public static readonly TimeSpan TiempoEspera = TimeSpan.FromSeconds(3);

    private readonly SemaphoreSlim _candado = new(1, 1);
    private IReadOnlyList<ServicioRevisado> _ultima = [];

    /// <summary>Última revisión; si todavía no hay ninguna, revisa en ese momento.</summary>
    public async Task<IReadOnlyList<ServicioRevisado>> ObtenerAsync(bool forzar, CancellationToken cancellationToken)
    {
        if (forzar || Volatile.Read(ref _ultima).Count == 0)
        {
            await RevisarAsync(cancellationToken);
        }

        return Volatile.Read(ref _ultima);
    }

    public async Task RevisarAsync(CancellationToken cancellationToken)
    {
        await _candado.WaitAsync(cancellationToken);
        try
        {
            var opciones = modulos.CurrentValue;
            var revisiones = await Task.WhenAll(
                RevisarBaseAsync("bd-transaccional", "Base de datos transaccional", lectura: false, cancellationToken),
                RevisarBaseAsync("bd-replica", "Base de datos réplica (solo lectura)", lectura: true, cancellationToken),
                RevisarModuloAsync("seguridad", "Seguridad Informática", opciones.Seguridad, EsRealSeguridad(opciones.Seguridad), cancellationToken),
                RevisarModuloAsync("almacen", "Almacén", opciones.Almacen, EsReal(opciones.Almacen), cancellationToken),
                RevisarModuloAsync("expediente", "Expediente Clínico", opciones.Expediente, EsReal(opciones.Expediente), cancellationToken),
                RevisarModuloAsync("trabajo-social", "Trabajo Social", opciones.TrabajoSocial, EsReal(opciones.TrabajoSocial), cancellationToken));

            Volatile.Write(ref _ultima, revisiones);
        }
        finally
        {
            _candado.Release();
        }
    }

    // Mismo criterio que los clientes: Seguridad solo es real con Modo=Http; los demás son simulados solo con Modo=Simulado.
    private static bool EsRealSeguridad(ModuloEndpointOptions opciones) =>
        string.Equals(opciones.Modo, "Http", StringComparison.OrdinalIgnoreCase);

    private static bool EsReal(ModuloEndpointOptions opciones) =>
        !string.Equals(opciones.Modo, "Simulado", StringComparison.OrdinalIgnoreCase);

    private async Task<ServicioRevisado> RevisarBaseAsync(string clave, string nombre, bool lectura, CancellationToken cancellationToken)
    {
        var reloj0 = Stopwatch.StartNew();
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TiempoEspera);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            DbContext db = lectura
                ? scope.ServiceProvider.GetRequiredService<FarmaciaReadDbContext>()
                : scope.ServiceProvider.GetRequiredService<FarmaciaWriteDbContext>();

            if (!await db.Database.CanConnectAsync(limite.Token))
            {
                return Revisado(clave, nombre, TipoServicio.Propio, EstadoServicio.SinRespuesta, null, "No acepta conexiones.");
            }

            var detalle = await DetalleBaseAsync(db, lectura, limite.Token);
            return Revisado(clave, nombre, TipoServicio.Propio, EstadoServicio.Disponible, reloj0.ElapsedMilliseconds, detalle);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "La {Base} no respondió a la revisión de disponibilidad", nombre);
            return Revisado(clave, nombre, TipoServicio.Propio, EstadoServicio.SinRespuesta, null,
                ex is OperationCanceledException ? $"No respondió en {TiempoEspera.TotalSeconds:0} s." : "No acepta conexiones.");
        }
    }

    private async Task<string> DetalleBaseAsync(DbContext db, bool lectura, CancellationToken cancellationToken)
    {
        if (db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "Base en memoria (modo de prueba).";
        }

        if (!lectura)
        {
            return "Recibe todas las escrituras.";
        }

        var escritura = configuration.GetConnectionString("WriteDatabase");
        var replica = configuration.GetConnectionString("ReadDatabase");
        if (string.IsNullOrWhiteSpace(replica) || string.Equals(replica, escritura, StringComparison.Ordinal))
        {
            return "Apunta a la misma base que la transaccional (sin réplica configurada).";
        }

        try
        {
            var enRecuperacion = await db.Database
                .SqlQueryRaw<bool>("SELECT pg_is_in_recovery() AS \"Value\"")
                .SingleAsync(cancellationToken);
            return enRecuperacion
                ? "Réplica en espera activa: recibe los cambios de la transaccional y solo acepta lecturas."
                : "Responde, pero no está en modo réplica: acepta escrituras.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "Responde a las consultas de lectura.";
        }
    }

    private async Task<ServicioRevisado> RevisarModuloAsync(
        string clave, string nombre, ModuloEndpointOptions opciones, bool esReal, CancellationToken cancellationToken)
    {
        if (!esReal)
        {
            return Revisado(clave, nombre, TipoServicio.Externo, EstadoServicio.Simulado, null,
                "Modo simulado: Farmacia responde con los ejemplos del contrato sin llamar al módulo.");
        }

        if (!Uri.TryCreate(opciones.UrlBase, UriKind.Absolute, out var baseUri))
        {
            return Revisado(clave, nombre, TipoServicio.Externo, EstadoServicio.SinRespuesta, null, "No tiene URL configurada.");
        }

        var ruta = string.IsNullOrWhiteSpace(opciones.RutaSalud) ? "/" : opciones.RutaSalud;
        var reloj0 = Stopwatch.StartNew();
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TiempoEspera);
        try
        {
            var http = httpClientFactory.CreateClient(ClienteHttp);
            using var respuesta = await http.GetAsync(new Uri(baseUri, ruta), HttpCompletionOption.ResponseHeadersRead, limite.Token);
            // Cualquier respuesta HTTP (aunque sea 401 o 404) significa que el módulo está arriba y contesta.
            return Revisado(clave, nombre, TipoServicio.Externo, EstadoServicio.Disponible, reloj0.ElapsedMilliseconds,
                $"Contestó HTTP {(int)respuesta.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("{Modulo} no respondió a la revisión de disponibilidad: {Error}", nombre, ex.Message);
            return Revisado(clave, nombre, TipoServicio.Externo, EstadoServicio.SinRespuesta, null,
                ex is OperationCanceledException ? $"No respondió en {TiempoEspera.TotalSeconds:0} s." : "Rechazó la conexión o no se encontró.");
        }
    }

    private ServicioRevisado Revisado(string clave, string nombre, string tipo, string estado, long? latencia, string detalle) =>
        new(clave, nombre, tipo, estado, latencia, reloj.GetUtcNow(), detalle);
}

/// <summary>Repite la revisión de disponibilidad cada cierto tiempo (EstadoServicios:IntervaloSegundos, 30 por omisión).</summary>
public sealed class MonitorServiciosWorker(MonitorServicios monitor, IConfiguration configuration, ILogger<MonitorServiciosWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalo = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("EstadoServicios:IntervaloSegundos", 30), 5, 3600));
        using var temporizador = new PeriodicTimer(intervalo);
        do
        {
            try
            {
                await monitor.RevisarAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falló la revisión de disponibilidad de servicios");
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }
}
