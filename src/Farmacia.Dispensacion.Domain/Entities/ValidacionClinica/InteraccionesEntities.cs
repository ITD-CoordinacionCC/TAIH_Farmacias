namespace Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;

/// <summary>
/// Entidad espejo de validacion_clinica.reglas_interacciones en Hospitalin.sql.
/// </summary>
public sealed class ReglaInteraccion
{
    public long ReglaInteraccionId { get; set; }
    public long MedicamentoId { get; set; }
    public long MedicamentoInteractuanteId { get; set; }
    public string NivelSeveridad { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string? Recomendacion { get; set; }
    public bool Activa { get; set; } = true;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Entidad espejo de validacion_clinica.evaluaciones_clinicas en Hospitalin.sql.
/// </summary>
public sealed class EvaluacionClinica
{
    public long EvaluacionId { get; set; }
    public long RecetaId { get; set; }
    public string PacienteReferencia { get; set; } = string.Empty;
    public string Resultado { get; set; } = "PENDIENTE";
    public bool InteraccionesDetectadas { get; set; }
    public bool DuplicidadesDetectadas { get; set; }
    public bool AlertasLasaDetectadas { get; set; }
    public bool DosisValidada { get; set; }
    public bool ViaValidada { get; set; }
    public string? Observaciones { get; set; }
    public string? EvaluadoPor { get; set; }
    public DateTimeOffset FechaEvaluacion { get; set; } = DateTimeOffset.UtcNow;
}
