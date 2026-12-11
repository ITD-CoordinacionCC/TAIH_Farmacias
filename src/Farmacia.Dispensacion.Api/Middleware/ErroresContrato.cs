using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;

namespace Farmacia.Dispensacion.Api.Middleware;

/// <summary>
/// Errores que ASP.NET responde antes de llegar al controlador (modelo inválido, ruta inexistente, método o tipo de
/// contenido no soportado), escritos con la lista errors[] de CONTRATO-HOSPITAL.md (sección 3).
/// </summary>
public static class ErroresContrato
{
    private const string CodigoDatosInvalidos = "DATOS_INVALIDOS";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Respuesta de <see cref="ApiBehaviorOptions.InvalidModelStateResponseFactory"/>.</summary>
    public static IActionResult ModeloInvalido(ActionContext contexto)
    {
        var parametrosCuerpo = contexto.ActionDescriptor.Parameters
            .Where(p => p.BindingInfo?.BindingSource == BindingSource.Body)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var entradas = contexto.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .ToList();
        var hayErrorDeJson = entradas.Any(e => e.Key.StartsWith('$'));

        var detalles = new List<string>();
        foreach (var (clave, entrada) in entradas)
        {
            if (clave.StartsWith('$'))
            {
                detalles.Add(clave == "$"
                    ? "El cuerpo de la petición no es un JSON válido."
                    : $"El campo '{Campo(clave, parametrosCuerpo)}' tiene un formato inválido o el JSON está incompleto.");
            }
            else if (clave.Length == 0 || parametrosCuerpo.Contains(clave))
            {
                // ASP.NET agrega este error junto con el del JSON; solo se reporta cuando de verdad falta el cuerpo.
                if (!hayErrorDeJson)
                {
                    detalles.Add("Falta el cuerpo de la petición: se espera {\"data\": {\"type\": ..., \"attributes\": {...}}}.");
                }
            }
            else if (string.IsNullOrEmpty(entrada!.AttemptedValue))
            {
                detalles.Add($"Falta el dato '{Campo(clave, parametrosCuerpo)}'.");
            }
            else
            {
                detalles.Add($"El dato '{Campo(clave, parametrosCuerpo)}' tiene un valor inválido: '{entrada.AttemptedValue}'.");
            }
        }

        if (detalles.Count == 0)
        {
            detalles.Add("Los datos de la petición no son válidos.");
        }

        var errores = detalles
            .Distinct()
            .Select(d => new ContratoErrorItem(CodigoDatosInvalidos, "Bad Request", d, StatusCodes.Status400BadRequest))
            .ToList();
        return new BadRequestObjectResult(new ContratoErrorResponse(errores));
    }

    /// <summary>Para <c>app.UseStatusCodePages</c>: respuestas de error que salieron sin cuerpo (404 de ruta, 405, 415).</summary>
    public static Task SinCuerpoAsync(StatusCodeContext contexto)
    {
        var http = contexto.HttpContext;
        var estado = http.Response.StatusCode;
        var (codigo, detalle) = estado switch
        {
            StatusCodes.Status404NotFound =>
                ("RECURSO_NO_ENCONTRADO", $"La ruta {http.Request.Method} {http.Request.Path} no existe en Farmacia."),
            StatusCodes.Status405MethodNotAllowed =>
                ("METODO_NO_PERMITIDO", $"La ruta {http.Request.Path} no acepta el método {http.Request.Method}."),
            StatusCodes.Status415UnsupportedMediaType =>
                ("TIPO_CONTENIDO_NO_SOPORTADO", "El cuerpo debe enviarse como JSON (Content-Type: application/json)."),
            _ => ($"ERROR_{estado}", "La petición no se pudo procesar.")
        };

        http.Response.ContentType = "application/json; charset=utf-8";
        var error = new ContratoErrorResponse(
            [new ContratoErrorItem(codigo, ReasonPhrases.GetReasonPhrase(estado), detalle, estado)]);
        return http.Response.WriteAsync(JsonSerializer.Serialize(error, JsonOptions));
    }

    /// <summary>Nombre del campo como lo escribe quien llama: sin "$.", sin el nombre del parámetro y en camelCase.</summary>
    private static string Campo(string clave, IReadOnlySet<string> parametrosCuerpo)
    {
        var campo = clave.TrimStart('$').TrimStart('.');
        var punto = campo.IndexOf('.');
        if (punto > 0 && parametrosCuerpo.Contains(campo[..punto]))
        {
            campo = campo[(punto + 1)..];
        }

        return string.Join('.', campo.Split('.').Select(s => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..]));
    }
}
