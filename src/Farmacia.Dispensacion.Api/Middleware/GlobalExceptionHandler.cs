using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;

namespace Farmacia.Dispensacion.Api.Middleware;

/// <summary>
/// Manejador global de excepciones (.NET IExceptionHandler) alineado con el formato
/// errors[] de CONTRATO-HOSPITAL.md (Sección 3).
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, errors) = exception switch
        {
            ValidationException validationEx => (
                StatusCodes.Status400BadRequest,
                validationEx.Errors
                    .Select(e => new ContratoErrorItem(
                        Code: "DATOS_INVALIDOS",
                        Title: "Bad Request",
                        Detail: e.ErrorMessage,
                        Status: StatusCodes.Status400BadRequest))
                    .ToList()),

            DomainException domainEx => (
                domainEx.StatusCode,
                new List<ContratoErrorItem>
                {
                    new(
                        Code: domainEx.Code,
                        Title: ResolveTitle(domainEx.StatusCode),
                        Detail: domainEx.Message,
                        Status: domainEx.StatusCode)
                }),

            _ => (
                StatusCodes.Status500InternalServerError,
                new List<ContratoErrorItem>
                {
                    new(
                        Code: "ERROR_INTERNO",
                        Title: "Internal Server Error",
                        Detail: "Ocurrió un error inesperado procesando la solicitud en Farmacia.",
                        Status: StatusCodes.Status500InternalServerError)
                })
        };

        if (status >= 500)
        {
            _logger.LogError(exception, "Excepción no controlada en {Path}", httpContext.Request.Path);
        }
        else
        {
            _logger.LogWarning("Excepción controlada ({Status}) en {Path}: {Message}",
                status, httpContext.Request.Path, exception.Message);
        }

        httpContext.Response.StatusCode = status;
        httpContext.Response.ContentType = "application/json; charset=utf-8";

        var payload = new ContratoErrorResponse(errors);
        await httpContext.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions), cancellationToken);
        return true;
    }

    private static string ResolveTitle(int statusCode) => statusCode switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        429 => "Too Many Requests",
        _ => "Error"
    };
}
