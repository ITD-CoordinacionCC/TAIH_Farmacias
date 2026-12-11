using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;

namespace Farmacia.Dispensacion.Api.Extensions;

/// <summary>
/// Deserializa payloads JSON aceptando tanto envoltorio oficial CONTRATO-HOSPITAL ({ data: { attributes } }),
/// como JSON plano directo o cuerpos vacíos en acciones POST sin parámetros obligatorios.
/// </summary>
public static class ContratoRequestReader
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task<T?> LeerAtributosAsync<T>(
        HttpRequest request,
        CancellationToken cancellationToken) where T : class
    {
        if (request.ContentLength == 0 || !request.Body.CanRead)
        {
            return null;
        }

        using var reader = new StreamReader(request.Body, leaveOpen: true);
        var raw = await reader.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("data", out var dataProp) &&
                dataProp.ValueKind == JsonValueKind.Object &&
                dataProp.TryGetProperty("attributes", out var attrsProp))
            {
                return attrsProp.Deserialize<T>(JsonOpts);
            }

            return root.Deserialize<T>(JsonOpts);
        }
        catch (JsonException ex)
        {
            // Un cuerpo mal formado es un error de quien llama (400), no de Farmacia (500).
            var campo = ex.Path?.TrimStart('$').TrimStart('.');
            throw new ValidationException([
                new ValidationFailure(
                    string.IsNullOrEmpty(campo) ? "data" : campo,
                    string.IsNullOrEmpty(campo)
                        ? "El cuerpo de la petición no es un JSON válido."
                        : $"El campo '{campo}' tiene un formato inválido.")
            ]);
        }
    }
}
