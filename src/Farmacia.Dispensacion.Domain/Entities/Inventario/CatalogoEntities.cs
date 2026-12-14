namespace Farmacia.Dispensacion.Domain.Entities.Inventario;

/// <summary>
/// Entidad espejo de inventario.medicamentos en Hospitalin.sql.
/// </summary>
public sealed class Medicamento
{
    public long MedicamentoId { get; set; }
    public string ClaveInstitucional { get; set; } = string.Empty;
    public string DenominacionGenerica { get; set; } = string.Empty;
    public string Concentracion { get; set; } = string.Empty;
    public string Presentacion { get; set; } = string.Empty;
    public List<string> ViasAdministracion { get; set; } = [];
    public string? GrupoTerapeutico { get; set; }
    public string? FraccionControlada { get; set; }
    public bool RequiereRedFria { get; set; }
    public bool AltoRiesgo { get; set; }
    public bool Activo { get; set; } = true;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Lote> Lotes { get; set; } = [];
}

/// <summary>
/// Entidad espejo de inventario.almacenes en Hospitalin.sql.
/// </summary>
public sealed class Almacen
{
    public long AlmacenId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Tipo { get; set; } = "CENTRAL";
    public string Ubicacion { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public bool Activo { get; set; } = true;
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Existencia> Existencias { get; set; } = [];
}

/// <summary>
/// Entidad espejo de inventario.lotes en Hospitalin.sql.
/// </summary>
public sealed class Lote
{
    public long LoteId { get; set; }
    public long MedicamentoId { get; set; }
    public string NumeroLote { get; set; } = string.Empty;
    public DateOnly? FechaFabricacion { get; set; }
    public DateOnly FechaCaducidad { get; set; }
    public string Estado { get; set; } = "ACTIVO";
    public decimal? TemperaturaArriboC { get; set; }
    public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

    public Medicamento? Medicamento { get; set; }
    public ICollection<Existencia> Existencias { get; set; } = [];
}

/// <summary>
/// Entidad espejo de inventario.existencias en Hospitalin.sql.
/// </summary>
public sealed class Existencia
{
    public long ExistenciaId { get; set; }
    public long LoteId { get; set; }
    public long AlmacenId { get; set; }
    public int CantidadExistente { get; set; }
    public int CantidadReservada { get; set; }
    public int CantidadMinima { get; set; }
    public long RowVersion { get; set; }
    public string? UbicacionFisica { get; set; }
    public DateTimeOffset FechaActualizacion { get; set; } = DateTimeOffset.UtcNow;

    public Lote? Lote { get; set; }
    public Almacen? Almacen { get; set; }

    /// <summary>
    /// Stock libre disponible para asignar bajo regla PEPS/FEFO.
    /// </summary>
    public int CantidadDisponible => Math.Max(0, CantidadExistente - CantidadReservada);
}

/// <summary>
/// Entidad espejo de inventario.movimientos_inventario en Hospitalin.sql.
/// </summary>
public sealed class MovimientoInventario
{
    public long MovimientoId { get; set; }
    public long LoteId { get; set; }
    public long AlmacenId { get; set; }
    public string TipoMovimiento { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public string Motivo { get; set; } = string.Empty;
    public string? Referencia { get; set; }
    public string? Observaciones { get; set; }
    public DateTimeOffset FechaMovimiento { get; set; } = DateTimeOffset.UtcNow;

    public Lote? Lote { get; set; }
    public Almacen? Almacen { get; set; }
}

/// <summary>Encabezado de una auditoría física cíclica (CDU-29).</summary>
public sealed class AuditoriaInventario
{
    public long AuditoriaId { get; set; }
    public string Folio { get; set; } = string.Empty;
    public long AlmacenId { get; set; }
    public string? UbicacionFisica { get; set; }
    public string Estado { get; set; } = "ABIERTA";
    public string? CreadoPor { get; set; }
    public DateTimeOffset FechaInicio { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaCierre { get; set; }
    public ICollection<DetalleAuditoriaInventario> Detalles { get; set; } = [];
}

/// <summary>Renglón ciego de auditoría. La cantidad teórica nunca se expone antes del conteo.</summary>
public sealed class DetalleAuditoriaInventario
{
    public long DetalleAuditoriaId { get; set; }
    public long AuditoriaId { get; set; }
    public long ExistenciaId { get; set; }
    public long LoteId { get; set; }
    public int CantidadTeorica { get; set; }
    public int? CantidadFisica { get; set; }
    public int? Diferencia { get; set; }
    public string? Justificacion { get; set; }
    public AuditoriaInventario? Auditoria { get; set; }
    public Lote? Lote { get; set; }
    public Existencia? Existencia { get; set; }
}
