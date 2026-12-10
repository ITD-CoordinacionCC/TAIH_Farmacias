using System.Text.Json;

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
}
