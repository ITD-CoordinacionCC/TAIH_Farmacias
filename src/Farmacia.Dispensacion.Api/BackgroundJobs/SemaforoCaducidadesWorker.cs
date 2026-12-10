using Farmacia.Dispensacion.Application.Features.Caducidades;
using MediatR;

namespace Farmacia.Dispensacion.Api.BackgroundJobs;

/// <summary>
/// Proceso automático y periódico (CDU-19) que genera el reporte de lotes en ROJO y CADUCADOS.
/// Se configura con Caducidades:EvaluacionAutomatica, Caducidades:IntervaloHoras y Caducidades:SegundosEsperaInicial.
/// </summary>
public sealed class SemaforoCaducidadesWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SemaforoCaducidadesWorker> _logger;

    public SemaforoCaducidadesWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<SemaforoCaducidadesWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var esperaInicial = TimeSpan.FromSeconds(Math.Max(0, _configuration.GetValue("Caducidades:SegundosEsperaInicial", 60)));
        var intervalo = TimeSpan.FromHours(Math.Clamp(_configuration.GetValue("Caducidades:IntervaloHoras", 24), 1, 168));

        try
        {
            await Task.Delay(esperaInicial, stoppingToken);
            using var timer = new PeriodicTimer(intervalo);

            do
            {
                await EjecutarAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal de la API.
        }
    }

    private async Task EjecutarAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var reporte = await sender.Send(new GenerarReporteCaducidadesCommand(), stoppingToken);
            _logger.LogInformation(
                "Semáforo de caducidades {Fecha}: {Rojos} lotes en rojo y {Caducados} caducados.",
                reporte.Fecha, reporte.LotesRojo, reporte.LotesCaducados);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Un fallo de una corrida no detiene el proceso; se reintenta en el siguiente intervalo.
            _logger.LogError(ex, "Falló la evaluación automática del semáforo de caducidades.");
        }
    }
}
