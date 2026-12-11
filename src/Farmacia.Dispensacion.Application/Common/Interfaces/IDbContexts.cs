using Farmacia.Dispensacion.Domain.Entities.Controlados;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Common.Interfaces;

/// <summary>
/// Contexto de escritura conectado al nodo primario de BD (Read-Write).
/// </summary>
public interface IWriteDbContext
{
    DbSet<ValidacionDerecho> ValidacionesDerecho { get; }
    DbSet<Receta> Recetas { get; }
    DbSet<DetalleReceta> DetallesReceta { get; }
    DbSet<DispensacionRegistro> Dispensaciones { get; }
    DbSet<DetalleDispensacion> DetallesDispensacion { get; }
    DbSet<Vale> Vales { get; }
    DbSet<CanjeVale> CanjesVales { get; }
    DbSet<SolicitudUrgente> SolicitudesUrgentes { get; }
    DbSet<Despacho> Despachos { get; }
    DbSet<DetalleDespacho> DetallesDespacho { get; }
    DbSet<Devolucion> Devoluciones { get; }
    DbSet<DetalleDevolucion> DetallesDevolucion { get; }

    DbSet<Medicamento> Medicamentos { get; }
    DbSet<Almacen> Almacenes { get; }
    DbSet<Lote> Lotes { get; }
    DbSet<Existencia> Existencias { get; }
    DbSet<MovimientoInventario> MovimientosInventario { get; }
    DbSet<BitacoraIntermodular> BitacoraIntermodular { get; }
    DbSet<CondicionAlmacenamiento> CondicionesAlmacenamiento { get; }
    DbSet<AuditoriaInventario> AuditoriasInventario { get; }
    DbSet<DetalleAuditoriaInventario> DetallesAuditoriaInventario { get; }

    DbSet<ReaccionAdversa> ReaccionesAdversas { get; }
    DbSet<ReglaInteraccion> ReglasInteracciones { get; }
    DbSet<EvaluacionClinica> EvaluacionesClinicas { get; }
    DbSet<ReglaDosisMaxima> ReglasDosisMaximas { get; }
    DbSet<AlertaLasa> AlertasLasa { get; }
    DbSet<AlternativaTerapeutica> AlternativasTerapeuticas { get; }

    DbSet<LibroControlRegistro> LibroControl { get; }
    DbSet<Custodia> Custodias { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default);
}

/// <summary>
/// Contexto de solo lectura conectado a la Réplica Read-Only (NoTracking).
/// Prohibido usarlo para decisiones previas de mutación de stock.
/// </summary>
public interface IReadDbContext
{
    IQueryable<ValidacionDerecho> ValidacionesDerecho { get; }
    IQueryable<Receta> Recetas { get; }
    IQueryable<DetalleReceta> DetallesReceta { get; }
    IQueryable<DispensacionRegistro> Dispensaciones { get; }
    IQueryable<DetalleDispensacion> DetallesDispensacion { get; }
    IQueryable<Vale> Vales { get; }
    IQueryable<CanjeVale> CanjesVales { get; }
    IQueryable<SolicitudUrgente> SolicitudesUrgentes { get; }
    IQueryable<Despacho> Despachos { get; }
    IQueryable<DetalleDespacho> DetallesDespacho { get; }
    IQueryable<Devolucion> Devoluciones { get; }
    IQueryable<DetalleDevolucion> DetallesDevolucion { get; }

    IQueryable<Medicamento> Medicamentos { get; }
    IQueryable<Almacen> Almacenes { get; }
    IQueryable<Lote> Lotes { get; }
    IQueryable<Existencia> Existencias { get; }
    IQueryable<MovimientoInventario> MovimientosInventario { get; }
    IQueryable<BitacoraIntermodular> BitacoraIntermodular { get; }
    IQueryable<CondicionAlmacenamiento> CondicionesAlmacenamiento { get; }
    IQueryable<AuditoriaInventario> AuditoriasInventario { get; }
    IQueryable<DetalleAuditoriaInventario> DetallesAuditoriaInventario { get; }

    IQueryable<ReaccionAdversa> ReaccionesAdversas { get; }
    IQueryable<ReglaInteraccion> ReglasInteracciones { get; }
    IQueryable<EvaluacionClinica> EvaluacionesClinicas { get; }
    IQueryable<ReglaDosisMaxima> ReglasDosisMaximas { get; }
    IQueryable<AlertaLasa> AlertasLasa { get; }
    IQueryable<AlternativaTerapeutica> AlternativasTerapeuticas { get; }

    IQueryable<LibroControlRegistro> LibroControl { get; }
    IQueryable<Custodia> Custodias { get; }
}
