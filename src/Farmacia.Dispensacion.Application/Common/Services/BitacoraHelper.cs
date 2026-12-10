using System.Text.Json;
using Farmacia.Dispensacion.Domain.Entities.Inventario;

namespace Farmacia.Dispensacion.Application.Common.Services;

/// <summary>
/// Construye registros de inventario.bitacora_intermodular con el detalle serializado en JSON (camelCase).
/// </summary>
public static class BitacoraHelper
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static BitacoraIntermodular Crear(
        string moduloOrigen,
        string moduloDestino,
        string tipoOperacion,
        string? referenciaId,
        object? detalle,
        string? observaciones = null,
        bool acuse = false)
    {
        var ahora = DateTimeOffset.UtcNow;
        return new BitacoraIntermodular
        {
            ModuloOrigen = moduloOrigen,
            ModuloDestino = moduloDestino,
            TipoOperacion = tipoOperacion,
            ReferenciaId = referenciaId,
            Detalle = detalle is null ? null : JsonSerializer.Serialize(detalle, JsonOpts),
            Fecha = ahora,
            Acuse = acuse,
            FechaAcuse = acuse ? ahora : null,
            Observaciones = observaciones
        };
    }
}
