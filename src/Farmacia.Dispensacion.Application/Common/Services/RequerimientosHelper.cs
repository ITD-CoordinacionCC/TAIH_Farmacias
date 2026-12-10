using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;

namespace Farmacia.Dispensacion.Application.Common.Services;

public sealed record HistorialRequerimientoItem(
    string Estado,
    string Fecha,
    string? PersonalUuid,
    string? Observaciones);

/// <summary>
/// Detalle JSON de un requerimiento en inventario.bitacora_intermodular (CDU-21).
/// </summary>
public sealed record DetalleRequerimiento(
    string FolioRequerimiento,
    string Origen,
    string? ClaveMedicamento,
    int? Cantidad,
    string Prioridad,
    string Estado,
    string Motivo,
    string? Referencia,
    string? FolioExterno,
    IReadOnlyList<HistorialRequerimientoItem> Historial,
    object? Extra = null);

/// <summary>
/// Crea, lee y actualiza requerimientos intermodulares (lo que Farmacia debe pedir) en la bitácora intermodular.
/// </summary>
public static class RequerimientosHelper
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    /// <summary>Arreglo (no conjunto) para que EF lo traduzca a SQL dentro de las consultas.</summary>
    public static readonly string[] TiposOperacion =
    [
        TipoOperacionBitacora.RequerimientoReposicion,
        TipoOperacionBitacora.RequerimientoDatosClinicos
    ];

    public static BitacoraIntermodular Crear(
        string origen,
        string moduloDestino,
        string? claveMedicamento,
        int? cantidad,
        string prioridad,
        string motivo,
        string? referencia,
        string? personalUuid,
        object? extra = null)
    {
        var folio = ContratoNormalizer.GenerarFolio("REQ");
        var ahora = DateTimeOffset.UtcNow;
        var detalle = new DetalleRequerimiento(
            folio,
            origen,
            claveMedicamento,
            cantidad,
            prioridad,
            EstadoRequerimiento.Pendiente,
            motivo,
            referencia,
            null,
            [new HistorialRequerimientoItem(EstadoRequerimiento.Pendiente, ContratoNormalizer.FormatearFechaHora(ahora), personalUuid, "Requerimiento registrado.")],
            extra);

        return new BitacoraIntermodular
        {
            ModuloOrigen = "FAR",
            ModuloDestino = moduloDestino,
            TipoOperacion = origen == OrigenRequerimiento.DatosClinicos
                ? TipoOperacionBitacora.RequerimientoDatosClinicos
                : TipoOperacionBitacora.RequerimientoReposicion,
            ReferenciaId = folio,
            Detalle = JsonSerializer.Serialize(detalle, JsonOpts),
            Fecha = ahora,
            Acuse = false,
            Observaciones = ContratoNormalizer.ConstruirMarcaFolio(folio)
        };
    }

    /// <summary>
    /// Lee el detalle aceptando también los requerimientos de baja técnica registrados antes del formato común.
    /// </summary>
    public static DetalleRequerimiento Leer(BitacoraIntermodular registro)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(registro.Detalle) ? "{}" : registro.Detalle);
        var raiz = doc.RootElement;

        string? Cadena(string nombre) =>
            raiz.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

        int? Entero(string nombre) =>
            raiz.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) ? v : null;

        var estado = Cadena("estado") ?? (registro.Acuse ? EstadoRequerimiento.Atendido : EstadoRequerimiento.Pendiente);
        var historial = raiz.TryGetProperty("historial", out var h) && h.ValueKind == JsonValueKind.Array
            ? h.Deserialize<List<HistorialRequerimientoItem>>(JsonOpts) ?? []
            : [new HistorialRequerimientoItem(estado, ContratoNormalizer.FormatearFechaHora(registro.Fecha), null, "Requerimiento registrado.")];

        return new DetalleRequerimiento(
            Cadena("folioRequerimiento") ?? registro.ReferenciaId ?? string.Empty,
            Cadena("origen") ?? (Cadena("folioBaja") is not null ? OrigenRequerimiento.BajaTecnica : OrigenRequerimiento.StockMinimo),
            Cadena("claveMedicamento"),
            Entero("cantidad"),
            Cadena("prioridad") ?? PrioridadRequerimiento.Normal,
            estado,
            Cadena("motivo") ?? string.Empty,
            Cadena("referencia") ?? Cadena("folioBaja"),
            Cadena("folioExterno"),
            historial,
            raiz.TryGetProperty("extra", out var extra) ? extra.Clone() : null);
    }

    /// <summary>
    /// Cambia el estado agregando la entrada al historial; ATENDIDO marca el acuse.
    /// </summary>
    public static DetalleRequerimiento CambiarEstado(
        BitacoraIntermodular registro,
        DetalleRequerimiento detalle,
        string nuevoEstado,
        string? personalUuid,
        string? observaciones,
        string? folioExterno = null)
    {
        var ahora = DateTimeOffset.UtcNow;
        var actualizado = detalle with
        {
            Estado = nuevoEstado,
            FolioExterno = folioExterno ?? detalle.FolioExterno,
            Historial = [.. detalle.Historial, new HistorialRequerimientoItem(nuevoEstado, ContratoNormalizer.FormatearFechaHora(ahora), personalUuid, observaciones)]
        };

        registro.Detalle = JsonSerializer.Serialize(actualizado, JsonOpts);
        registro.Acuse = nuevoEstado == EstadoRequerimiento.Atendido;
        registro.FechaAcuse = registro.Acuse ? ahora : null;
        return actualizado;
    }

    /// <summary>
    /// Agrega una nota al historial sin cambiar el estado (por ejemplo, Almacén no disponible).
    /// </summary>
    public static DetalleRequerimiento AgregarNota(BitacoraIntermodular registro, DetalleRequerimiento detalle, string? personalUuid, string nota)
    {
        var actualizado = detalle with
        {
            Historial = [.. detalle.Historial, new HistorialRequerimientoItem(detalle.Estado, ContratoNormalizer.FormatearFechaHora(DateTimeOffset.UtcNow), personalUuid, nota)]
        };
        registro.Detalle = JsonSerializer.Serialize(actualizado, JsonOpts);
        return actualizado;
    }
}
