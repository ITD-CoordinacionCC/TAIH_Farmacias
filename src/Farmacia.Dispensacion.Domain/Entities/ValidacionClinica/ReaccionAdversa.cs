namespace Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;

/// <summary>
/// Entidad espejo de validacion_clinica.reacciones_adversas en Hospitalin.sql.
/// </summary>
public sealed class ReaccionAdversa
{
    public long ReaccionId { get; set; }
    public string PacienteReferencia { get; set; } = string.Empty;
    public long MedicamentoId { get; set; }
    public long? LoteId { get; set; }
    public long? RecetaId { get; set; }
    public string DescripcionReaccion { get; set; } = string.Empty;
    public string Gravedad { get; set; } = string.Empty;
    public string? Causalidad { get; set; }
    public string? Desenlace { get; set; }
    public string Estado { get; set; } = "SOSPECHA";
    public string? ReportadoPor { get; set; }
    public string? ConfirmadoPor { get; set; }
    public DateTimeOffset FechaReporte { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaConfirmacion { get; set; }
    public string? Observaciones { get; set; }
}
