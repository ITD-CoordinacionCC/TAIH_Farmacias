using Farmacia.Dispensacion.Application.Features.Requerimientos;
using MediatR;

namespace Farmacia.Dispensacion.Api.BackgroundJobs;

/// <summary>
/// Proceso automático (CDU-21) que consolida lo que Farmacia debe pedir: stock mínimo crítico, vales sin surtir
/// y datos clínicos faltantes. Se configura con Requerimientos:ConsolidacionAutomatica, Requerimientos:IntervaloMinutos
/// y Requerimientos:SegundosEsperaInicial.
/// </summary>
public sealed class RequerimientosWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RequerimientosWorker> _logger;

    public RequerimientosWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<RequerimientosWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var esperaInicial = TimeSpan.FromSeconds(Math.Max(0, _configuration.GetValue("Requerimientos:SegundosEsperaInicial", 30)));
        var intervalo = TimeSpan.FromMinutes(Math.Clamp(_configuration.GetValue("Requerimientos:IntervaloMinutos", 60), 1, 1440));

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
            var resultado = await sender.Send(new ConsolidarRequerimientosCommand(), stoppingToken);
            _logger.LogInformation(
                "Requerimientos consolidados: {Stock} por stock mínimo, {Vales} por vales sin surtir y {Datos} por datos clínicos faltantes.",
                resultado.StockMinimo, resultado.ValesPendientes, resultado.DatosClinicos);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Un fallo de una corrida no detiene el proceso; se reintenta en el siguiente intervalo.
            _logger.LogError(ex, "Falló la consolidación automática de requerimientos.");
        }
    }
}
