namespace Farmacia.Dispensacion.Domain.Entities.Inventario;

/// <summary>
/// Entidad espejo de inventario.condiciones_almacenamiento en Hospitalin.sql (lecturas de sensores por almacén).
/// </summary>
public sealed class CondicionAlmacenamiento
{
    public long LecturaId { get; set; }
    public long AlmacenId { get; set; }
    public decimal? Temperatura { get; set; }
    public decimal? Humedad { get; set; }
    public decimal? Iluminacion { get; set; }
    public DateTimeOffset FechaHora { get; set; } = DateTimeOffset.UtcNow;
    public string? OrigenSensor { get; set; }
    public string? Observaciones { get; set; }

    public Almacen? Almacen { get; set; }
}
