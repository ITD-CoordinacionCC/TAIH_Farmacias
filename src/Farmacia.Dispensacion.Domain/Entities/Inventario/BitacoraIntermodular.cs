namespace Farmacia.Dispensacion.Domain.Entities.Inventario;

/// <summary>
/// Entidad espejo de inventario.bitacora_intermodular en Hospitalin.sql.
/// Registra los eventos que Farmacia envía o recibe de otros módulos; mientras el destino no publique
/// su endpoint, el registro queda con acuse = false como pendiente de envío.
/// </summary>
public sealed class BitacoraIntermodular
{
    public long BitacoraId { get; set; }
    public string ModuloOrigen { get; set; } = string.Empty;
    public string ModuloDestino { get; set; } = string.Empty;
    public string TipoOperacion { get; set; } = string.Empty;
    public string? ReferenciaId { get; set; }
    public string? Detalle { get; set; }
    public DateTimeOffset Fecha { get; set; } = DateTimeOffset.UtcNow;
    public bool Acuse { get; set; }
    public DateTimeOffset? FechaAcuse { get; set; }
    public string? AcusePor { get; set; }
    public string? EstadoEnvio { get; set; }
    public DateTimeOffset? FechaTransito { get; set; }
    public string? Observaciones { get; set; }
}
