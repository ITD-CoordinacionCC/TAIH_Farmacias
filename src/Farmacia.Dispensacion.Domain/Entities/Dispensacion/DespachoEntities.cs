namespace Farmacia.Dispensacion.Domain.Entities.Dispensacion;

/// <summary>
/// Entidad espejo de dispensacion.solicitudes_urgentes en Hospitalin.sql.
/// </summary>
public sealed class SolicitudUrgente
{
    public long SolicitudUrgenteId { get; set; }
    public string ReferenciaUrgencia { get; set; } = string.Empty;
    public long MedicamentoId { get; set; }
    public int CantidadSolicitada { get; set; }
    public string Prioridad { get; set; } = "STAT";
    public string Estado { get; set; } = "SOLICITADA";
    public string? SolicitanteReferencia { get; set; }
    public DateTimeOffset FechaSolicitud { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaAtencion { get; set; }
    public string? Observaciones { get; set; }
    public string? PrecintoId { get; set; }
    public DateTimeOffset? FechaAperturaPrecinto { get; set; }
    public string EstadoConciliacion { get; set; } = "PENDIENTE";
    public DateTimeOffset? FechaConciliacion { get; set; }
    public string? ConciliadoPor { get; set; }
}

/// <summary>
/// Entidad espejo de dispensacion.despachos en Hospitalin.sql.
/// </summary>
public sealed class Despacho
{
    public long DespachoId { get; set; }
    public string TipoDespacho { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public string? ReferenciaExterna { get; set; }
    public string? SolicitadoPor { get; set; }
    public string Estado { get; set; } = "SOLICITADO";
    public DateTimeOffset FechaSolicitud { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaEntrega { get; set; }
    public string? RecibidoPor { get; set; }
    public string? Observaciones { get; set; }
    public DateTimeOffset? VentanaInicioUtc { get; set; }
    public DateTimeOffset? VentanaFinUtc { get; set; }
    public string? VersionOrdenes { get; set; }
    public string? TipoIntervencion { get; set; }
    public string? AnestesiologoUuid { get; set; }
    public string? ConsumoRealJson { get; set; }
    public string? HojaConsumoReferencia { get; set; }
    public string EstadoConciliacionKit { get; set; } = "PENDIENTE";
    public DateTimeOffset? FechaConciliacionKit { get; set; }
    public string? ConciliadoPorKit { get; set; }

    public ICollection<DetalleDespacho> Detalles { get; set; } = [];
}

/// <summary>
/// Entidad espejo de dispensacion.detalles_despacho en Hospitalin.sql.
/// </summary>
public sealed class DetalleDespacho
{
    public long DetalleDespachoId { get; set; }
    public long DespachoId { get; set; }
    public long MedicamentoId { get; set; }
    public long LoteId { get; set; }
    public long AlmacenId { get; set; }
    public int Cantidad { get; set; }
    public string? Observaciones { get; set; }

    public Despacho? Despacho { get; set; }
}

/// <summary>
/// Entidad espejo de dispensacion.devoluciones en Hospitalin.sql.
/// </summary>
public sealed class Devolucion
{
    public long DevolucionId { get; set; }
    public long? DispensacionId { get; set; }
    public string? ReferenciaExterna { get; set; }
    public string Motivo { get; set; } = string.Empty;
    public string Estado { get; set; } = "REGISTRADA";
    public string? RegistradoPor { get; set; }
    public DateTimeOffset FechaDevolucion { get; set; } = DateTimeOffset.UtcNow;
    public string? Observaciones { get; set; }

    public DispensacionRegistro? Dispensacion { get; set; }
    public ICollection<DetalleDevolucion> Detalles { get; set; } = [];
}

/// <summary>
/// Entidad espejo de dispensacion.detalles_devolucion en Hospitalin.sql.
/// </summary>
public sealed class DetalleDevolucion
{
    public long DetalleDevolucionId { get; set; }
    public long DevolucionId { get; set; }
    public long LoteId { get; set; }
    public int Cantidad { get; set; }
    public string Condicion { get; set; } = "INTEGRO";
    public bool ReincorporarInventario { get; set; }
    public string? Observaciones { get; set; }

    public Devolucion? Devolucion { get; set; }
}
