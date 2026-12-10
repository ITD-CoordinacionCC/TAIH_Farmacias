namespace Farmacia.Dispensacion.Domain.Entities.Controlados;

/// <summary>
/// Entidad espejo de controlados.libro_control en Hospitalin.sql (Libro Oficial de Narcóticos).
/// Los asientos son de solo inserción: el contexto de escritura rechaza modificarlos o borrarlos.
/// </summary>
public sealed class LibroControlRegistro
{
    public long RegistroId { get; set; }
    public long MedicamentoId { get; set; }
    public long LoteId { get; set; }
    public long AlmacenId { get; set; }
    public string TipoRegistro { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public int SaldoResultante { get; set; }
    public string? DocumentoReferencia { get; set; }
    public string ResponsableReferencia { get; set; } = string.Empty;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;
    public string? Observaciones { get; set; }
}
