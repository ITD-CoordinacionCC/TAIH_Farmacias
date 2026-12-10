using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Farmacia.Dispensacion.Application.Common.Behaviors;

/// <summary>
/// Registra trazabilidad y latencia de cada Command y Query ejecutado vía MediatR.
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;

    public LoggingBehavior(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    {
        _logger = logger;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var stopwatch = Stopwatch.StartNew();

        _logger.LogInformation("Ejecutando CQRS {RequestName}", requestName);
        var response = await next();
        stopwatch.Stop();

        _logger.LogInformation("Completado CQRS {RequestName} en {ElapsedMs} ms", requestName, stopwatch.ElapsedMilliseconds);
        return response;
    }
}
