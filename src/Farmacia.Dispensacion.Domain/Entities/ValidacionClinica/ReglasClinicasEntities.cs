namespace Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;

/// <summary>
/// Entidad espejo de validacion_clinica.reglas_dosis_maximas en Hospitalin.sql.
/// periodo_referencia: DOSIS (por toma) o DIA (acumulado en 24 horas).
/// </summary>
public sealed class ReglaDosisMaxima
{
    public long ReglaDosisId { get; set; }
    public long MedicamentoId { get; set; }
    public string GrupoEtario { get; set; } = "ADULTO";
    public decimal DosisMaxima { get; set; }
    public string UnidadMedida { get; set; } = string.Empty;
    public string? PeriodoReferencia { get; set; }
    public string? Observaciones { get; set; }
    public bool Activa { get; set; } = true;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Entidad espejo de validacion_clinica.alertas_lasa en Hospitalin.sql (medicamentos de aspecto o nombre parecido).
/// </summary>
public sealed class AlertaLasa
{
    public long AlertaLasaId { get; set; }
    public long MedicamentoId { get; set; }
    public long MedicamentoSimilarId { get; set; }
    public string TipoSimilitud { get; set; } = "NOMBRE";
    public string Descripcion { get; set; } = string.Empty;
    public string? MedidaPrevencion { get; set; }
    public bool Activa { get; set; } = true;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Relación de equivalencia terapéutica mantenida por Farmacia.</summary>
public sealed class AlternativaTerapeutica
{
    public long AlternativaId { get; set; }
    public long MedicamentoOrigenId { get; set; }
    public long MedicamentoAlternativoId { get; set; }
    public string Justificacion { get; set; } = string.Empty;
    public bool RequiereAutorizacionMedica { get; set; } = true;
    public bool Activa { get; set; } = true;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;
}
