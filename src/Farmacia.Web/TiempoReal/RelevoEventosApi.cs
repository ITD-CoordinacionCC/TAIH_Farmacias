using Farmacia.Web.Configuracion;
using Farmacia.Web.Seguridad;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Options;

namespace Farmacia.Web.TiempoReal;

/// <summary>
/// Escucha /hubs/eventos de la API con el token de servicio de la Web y reenvía cada evento a los navegadores por
/// <see cref="NotificacionesHub"/>. El navegador nunca habla con la API (contrato del hospital, sección 5).
/// Si la API no está, reintenta sin detener la Web: las pantallas siguen funcionando, solo sin avisos en vivo.
/// </summary>
public sealed class RelevoEventosApi(
    IServiceScopeFactory scopes,
    IOptions<OpcionesApi> api,
    IHubContext<NotificacionesHub> navegadores,
    ILogger<RelevoEventosApi> logger) : BackgroundService
{
    private const string RutaHubApi = "hubs/eventos";
    private const string MensajeApi = "evento";
    private static readonly TimeSpan[] Esperas =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    private string? _token;
    private DateTimeOffset _tokenExpira = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!api.Value.TiempoReal)
        {
            return;
        }

        var bases = api.Value.UrlsEventos.Count > 0 ? api.Value.UrlsEventos : [api.Value.UrlBase];
        await Task.WhenAll(bases.Distinct(StringComparer.OrdinalIgnoreCase).Select(urlBase =>
            EscucharApiAsync(urlBase, stoppingToken)));
    }

    private async Task EscucharApiAsync(string urlBase, CancellationToken stoppingToken)
    {
        var url = new Uri(new Uri(urlBase.TrimEnd('/') + "/"), RutaHubApi);
        await using var conexion = new HubConnectionBuilder()
            .WithUrl(url, opciones => opciones.AccessTokenProvider = () => ObtenerTokenAsync(stoppingToken))
            .WithAutomaticReconnect(new ReintentoSinFin())
            .Build();

        conexion.On<EventoApi>(MensajeApi, ReenviarAsync);
        conexion.Reconnecting += error =>
        {
            logger.LogWarning(error, "Se perdió la conexión en tiempo real con la API; reintentando.");
            return Task.CompletedTask;
        };
        conexion.Reconnected += _ =>
        {
            logger.LogInformation("Conexión en tiempo real con la API restablecida.");
            return Task.CompletedTask;
        };

        // WithAutomaticReconnect solo cubre conexiones que ya se habían abierto; el primer intento se reintenta aquí.
        for (var intento = 0; !stoppingToken.IsCancellationRequested; intento++)
        {
            try
            {
                await conexion.StartAsync(stoppingToken);
                logger.LogInformation("Conectado a {Url} para recibir eventos en tiempo real.", url);
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _token = null;
                var espera = Esperas[Math.Min(intento + 1, Esperas.Length - 1)];
                logger.LogWarning("No se pudo conectar a {Url} ({Error}); nuevo intento en {Segundos} s.",
                    url, ex.Message, espera.TotalSeconds);
                await Task.Delay(espera, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Apagado normal de la Web.
        }
    }

    private async Task ReenviarAsync(EventoApi evento)
    {
        var (aviso, roles) = DestinatariosEvento.Resolver(evento);
        try
        {
            await navegadores.Clients.Groups(roles.Select(NotificacionesHub.Grupo).ToList())
                .SendAsync(NotificacionesHub.Mensaje, aviso);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo reenviar el evento {Tipo} a los navegadores.", evento.TipoOperacion);
        }
    }

    private async Task<string?> ObtenerTokenAsync(CancellationToken cancelacion)
    {
        if (_token is not null && DateTimeOffset.UtcNow < _tokenExpira)
        {
            return _token;
        }

        using var scope = scopes.CreateScope();
        var autenticacion = scope.ServiceProvider.GetRequiredService<AutenticacionService>();
        var token = await autenticacion.PedirTokenServicioAsync(cancelacion)
                    ?? throw new InvalidOperationException("La API no entregó el token de servicio de la Web.");

        _token = token.AccessToken;
        _tokenExpira = DateTimeOffset.UtcNow.AddSeconds(Math.Max(30, token.ExpiresIn - 60));
        return _token;
    }

    /// <summary>Reintenta para siempre: 0, 2, 5, 10 y luego cada 30 segundos.</summary>
    private sealed class ReintentoSinFin : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext contexto) =>
            Esperas[(int)Math.Min(contexto.PreviousRetryCount, Esperas.Length - 1)];
    }
}
