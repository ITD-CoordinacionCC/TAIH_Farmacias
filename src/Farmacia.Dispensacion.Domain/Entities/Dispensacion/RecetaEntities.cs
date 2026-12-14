namespace Farmacia.Dispensacion.Domain.Entities.Dispensacion;

/// <summary>
/// Entidad espejo de dispensacion.validaciones_derecho en Hospitalin.sql.
/// </summary>
public sealed class ValidacionDerecho
{
    public long ValidacionId { get; set; }
    public string PacienteReferencia { get; set; } = string.Empty;
    public string NssCurp { get; set; } = string.Empty;
    public string? CedulaTrabajoSocial { get; set; }
    public bool DerechoVigente { get; set; }
    public string Resultado { get; set; } = string.Empty;
    public string? Observaciones { get; set; }
    public DateTimeOffset FechaValidacion { get; set; } = DateTimeOffset.UtcNow;
    public string? UsuarioReferencia { get; set; }
}

/// <summary>
/// Entidad espejo de dispensacion.recetas en Hospitalin.sql.
/// </summary>
public sealed class Receta
{
    public long RecetaId { get; set; }
    public string Folio { get; set; } = string.Empty;
    public string PacienteReferencia { get; set; } = string.Empty;
    public string MedicoCedula { get; set; } = string.Empty;
    public DateTimeOffset FechaPrescripcion { get; set; }
    public DateOnly FechaVigencia { get; set; }
    public string Origen { get; set; } = "CONSULTA_EXTERNA";
    public string Estado { get; set; } = "RECIBIDA";
    public bool EsResurtible { get; set; }
    public int NumeroResurtidos { get; set; }
    public int MaximoResurtidos { get; set; }
    public int IntervaloResurtidoDias { get; set; } = 30;
    public DateOnly? FechaSiguienteResurtido { get; set; }
    public string? Observaciones { get; set; }
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<DetalleReceta> Detalles { get; set; } = [];
    public ICollection<DispensacionRegistro> Dispensaciones { get; set; } = [];
}

/// <summary>
/// Entidad espejo de dispensacion.detalles_receta en Hospitalin.sql.
/// </summary>
public sealed class DetalleReceta
{
    public long DetalleRecetaId { get; set; }
    public long RecetaId { get; set; }
    public long MedicamentoId { get; set; }
    public string Dosis { get; set; } = string.Empty;
    public string ViaAdministracion { get; set; } = string.Empty;
    public string? Frecuencia { get; set; }
    public int? DuracionDias { get; set; }
    public int CantidadPrescrita { get; set; }
    public int CantidadDispensada { get; set; }
    public string? Indicaciones { get; set; }

    public Receta? Receta { get; set; }
    public ICollection<Vale> Vales { get; set; } = [];
}

/// <summary>
/// Entidad espejo de dispensacion.dispensaciones en Hospitalin.sql.
/// </summary>
public sealed class DispensacionRegistro
{
    public long DispensacionId { get; set; }
    public long RecetaId { get; set; }
    public string Estado { get; set; } = "EN_PROCESO";
    public string? AuxiliarReferencia { get; set; }
    public DateTimeOffset? FechaAlistamiento { get; set; }
    public DateTimeOffset? FechaEntrega { get; set; }
    public string? Observaciones { get; set; }
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

    public Receta? Receta { get; set; }
    public ICollection<DetalleDispensacion> Detalles { get; set; } = [];
}

/// <summary>
/// Entidad espejo de dispensacion.detalles_dispensacion en Hospitalin.sql.
/// </summary>
public sealed class DetalleDispensacion
{
    public long DetalleDispensacionId { get; set; }
    public long DispensacionId { get; set; }
    public long DetalleRecetaId { get; set; }
    public long LoteId { get; set; }
    public long AlmacenId { get; set; }
    public int Cantidad { get; set; }
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

    public DispensacionRegistro? Dispensacion { get; set; }
    public DetalleReceta? DetalleReceta { get; set; }
}

/// <summary>
/// Entidad espejo de dispensacion.vales en Hospitalin.sql.
/// </summary>
public sealed class Vale
{
    public long ValeId { get; set; }
    public string Folio { get; set; } = string.Empty;
    public string CodigoBarras { get; set; } = string.Empty;
    public long DetalleRecetaId { get; set; }
    public int CantidadPendiente { get; set; }
    public DateTimeOffset FechaEmision { get; set; } = DateTimeOffset.UtcNow;
    public DateOnly FechaVigencia { get; set; }
    public string Estado { get; set; } = "PENDIENTE";
    public string? Observaciones { get; set; }

    public DetalleReceta? DetalleReceta { get; set; }
    public ICollection<CanjeVale> Canjes { get; set; } = [];
}

/// <summary>
/// Entidad espejo de dispensacion.canjes_vales en Hospitalin.sql.
/// </summary>
public sealed class CanjeVale
{
    public long CanjeId { get; set; }
    public long ValeId { get; set; }
    public long DispensacionId { get; set; }
    public int CantidadEntregada { get; set; }
    public string? PersonalReferencia { get; set; }
    public DateTimeOffset FechaCanje { get; set; } = DateTimeOffset.UtcNow;

    public Vale? Vale { get; set; }
    public DispensacionRegistro? Dispensacion { get; set; }
}
