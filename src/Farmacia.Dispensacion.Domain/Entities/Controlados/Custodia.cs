namespace Farmacia.Dispensacion.Domain.Entities.Controlados;

/// <summary>
/// Entidad espejo de controlados.custodias en Hospitalin.sql (responsable del resguardo en bóveda de un almacén).
/// </summary>
public sealed class Custodia
{
    public long CustodiaId { get; set; }
    public string ResponsableReferencia { get; set; } = string.Empty;
    public string Cargo { get; set; } = string.Empty;
    public long AlmacenId { get; set; }
    public DateTimeOffset FechaInicio { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaFin { get; set; }
    public bool Activa { get; set; } = true;
    public string? Observaciones { get; set; }
}
