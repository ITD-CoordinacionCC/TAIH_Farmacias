using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Controlados;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Infrastructure.Persistence;

/// <summary>
/// Contexto de escritura conectado a la Base Primaria (Read-Write).
/// </summary>
public sealed class FarmaciaWriteDbContext : DbContext, IWriteDbContext
{
    public FarmaciaWriteDbContext(DbContextOptions<FarmaciaWriteDbContext> options) : base(options)
    {
    }

    public DbSet<ValidacionDerecho> ValidacionesDerecho => Set<ValidacionDerecho>();
    public DbSet<Receta> Recetas => Set<Receta>();
    public DbSet<DetalleReceta> DetallesReceta => Set<DetalleReceta>();
    public DbSet<DispensacionRegistro> Dispensaciones => Set<DispensacionRegistro>();
    public DbSet<DetalleDispensacion> DetallesDispensacion => Set<DetalleDispensacion>();
    public DbSet<Vale> Vales => Set<Vale>();
    public DbSet<CanjeVale> CanjesVales => Set<CanjeVale>();
    public DbSet<SolicitudUrgente> SolicitudesUrgentes => Set<SolicitudUrgente>();
    public DbSet<Despacho> Despachos => Set<Despacho>();
    public DbSet<DetalleDespacho> DetallesDespacho => Set<DetalleDespacho>();
    public DbSet<Devolucion> Devoluciones => Set<Devolucion>();
    public DbSet<DetalleDevolucion> DetallesDevolucion => Set<DetalleDevolucion>();

    public DbSet<Medicamento> Medicamentos => Set<Medicamento>();
    public DbSet<Almacen> Almacenes => Set<Almacen>();
    public DbSet<Lote> Lotes => Set<Lote>();
    public DbSet<Existencia> Existencias => Set<Existencia>();
    public DbSet<MovimientoInventario> MovimientosInventario => Set<MovimientoInventario>();
    public DbSet<BitacoraIntermodular> BitacoraIntermodular => Set<BitacoraIntermodular>();
    public DbSet<CondicionAlmacenamiento> CondicionesAlmacenamiento => Set<CondicionAlmacenamiento>();
    public DbSet<AuditoriaInventario> AuditoriasInventario => Set<AuditoriaInventario>();
    public DbSet<DetalleAuditoriaInventario> DetallesAuditoriaInventario => Set<DetalleAuditoriaInventario>();

    public DbSet<ReaccionAdversa> ReaccionesAdversas => Set<ReaccionAdversa>();
    public DbSet<ReglaInteraccion> ReglasInteracciones => Set<ReglaInteraccion>();
    public DbSet<EvaluacionClinica> EvaluacionesClinicas => Set<EvaluacionClinica>();
    public DbSet<ReglaDosisMaxima> ReglasDosisMaximas => Set<ReglaDosisMaxima>();
    public DbSet<AlertaLasa> AlertasLasa => Set<AlertaLasa>();
    public DbSet<AlternativaTerapeutica> AlternativasTerapeuticas => Set<AlternativaTerapeutica>();

    public DbSet<LibroControlRegistro> LibroControl => Set<LibroControlRegistro>();
    public DbSet<Custodia> Custodias => Set<Custodia>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FarmaciaWriteDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        IncrementarVersionesDeExistencia();
        ValidarLibroControlInmutable();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        IncrementarVersionesDeExistencia();
        ValidarLibroControlInmutable();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void IncrementarVersionesDeExistencia()
    {
        foreach (var entry in ChangeTracker.Entries<Existencia>().Where(e => e.State == EntityState.Modified))
        {
            entry.Entity.RowVersion++;
        }
    }

    /// <summary>
    /// Los asientos del Libro Oficial de Narcóticos son de solo inserción.
    /// </summary>
    private void ValidarLibroControlInmutable()
    {
        if (ChangeTracker.Entries<LibroControlRegistro>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new BusinessRuleException(
                "LIBRO_CONTROL_INMUTABLE",
                "Los asientos del Libro Oficial de Narcóticos no se pueden modificar ni eliminar.");
        }
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        // InMemoryDatabase (usado en CI/UnitTests) no soporta transacciones relacionales.
        if (!Database.IsRelational())
        {
            try
            {
                await operation(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConcurrencyConflictException("INVENTARIO_CONCURRENCIA", "Otra operación modificó las existencias; vuelva a consultar y reintente.");
            }
            return;
        }

        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConcurrencyConflictException("INVENTARIO_CONCURRENCIA", "Otra operación modificó las existencias; vuelva a consultar y reintente.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}

/// <summary>
/// Contexto de solo lectura conectado a la Réplica Read-Only con NoTracking habilitado.
/// </summary>
public sealed class FarmaciaReadDbContext : DbContext, IReadDbContext
{
    public FarmaciaReadDbContext(DbContextOptions<FarmaciaReadDbContext> options) : base(options)
    {
        ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
    }

    public DbSet<ValidacionDerecho> ValidacionesDerechoSet => Set<ValidacionDerecho>();
    public DbSet<Receta> RecetasSet => Set<Receta>();
    public DbSet<DetalleReceta> DetallesRecetaSet => Set<DetalleReceta>();
    public DbSet<DispensacionRegistro> DispensacionesSet => Set<DispensacionRegistro>();
    public DbSet<DetalleDispensacion> DetallesDispensacionSet => Set<DetalleDispensacion>();
    public DbSet<Vale> ValesSet => Set<Vale>();
    public DbSet<CanjeVale> CanjesValesSet => Set<CanjeVale>();
    public DbSet<SolicitudUrgente> SolicitudesUrgentesSet => Set<SolicitudUrgente>();
    public DbSet<Despacho> DespachosSet => Set<Despacho>();
    public DbSet<DetalleDespacho> DetallesDespachoSet => Set<DetalleDespacho>();
    public DbSet<Devolucion> DevolucionesSet => Set<Devolucion>();
    public DbSet<DetalleDevolucion> DetallesDevolucionSet => Set<DetalleDevolucion>();
    public DbSet<Medicamento> MedicamentosSet => Set<Medicamento>();
    public DbSet<Almacen> AlmacenesSet => Set<Almacen>();
    public DbSet<Lote> LotesSet => Set<Lote>();
    public DbSet<Existencia> ExistenciasSet => Set<Existencia>();
    public DbSet<MovimientoInventario> MovimientosInventarioSet => Set<MovimientoInventario>();
    public DbSet<BitacoraIntermodular> BitacoraIntermodularSet => Set<BitacoraIntermodular>();
    public DbSet<CondicionAlmacenamiento> CondicionesAlmacenamientoSet => Set<CondicionAlmacenamiento>();
    public DbSet<AuditoriaInventario> AuditoriasInventarioSet => Set<AuditoriaInventario>();
    public DbSet<DetalleAuditoriaInventario> DetallesAuditoriaInventarioSet => Set<DetalleAuditoriaInventario>();
    public DbSet<ReaccionAdversa> ReaccionesAdversasSet => Set<ReaccionAdversa>();
    public DbSet<ReglaInteraccion> ReglasInteraccionesSet => Set<ReglaInteraccion>();
    public DbSet<EvaluacionClinica> EvaluacionesClinicasSet => Set<EvaluacionClinica>();
    public DbSet<ReglaDosisMaxima> ReglasDosisMaximasSet => Set<ReglaDosisMaxima>();
    public DbSet<AlertaLasa> AlertasLasaSet => Set<AlertaLasa>();
    public DbSet<AlternativaTerapeutica> AlternativasTerapeuticasSet => Set<AlternativaTerapeutica>();
    public DbSet<LibroControlRegistro> LibroControlSet => Set<LibroControlRegistro>();
    public DbSet<Custodia> CustodiasSet => Set<Custodia>();

    public IQueryable<ValidacionDerecho> ValidacionesDerecho => ValidacionesDerechoSet.AsNoTracking();
    public IQueryable<Receta> Recetas => RecetasSet.AsNoTracking();
    public IQueryable<DetalleReceta> DetallesReceta => DetallesRecetaSet.AsNoTracking();
    public IQueryable<DispensacionRegistro> Dispensaciones => DispensacionesSet.AsNoTracking();
    public IQueryable<DetalleDispensacion> DetallesDispensacion => DetallesDispensacionSet.AsNoTracking();
    public IQueryable<Vale> Vales => ValesSet.AsNoTracking();
    public IQueryable<CanjeVale> CanjesVales => CanjesValesSet.AsNoTracking();
    public IQueryable<SolicitudUrgente> SolicitudesUrgentes => SolicitudesUrgentesSet.AsNoTracking();
    public IQueryable<Despacho> Despachos => DespachosSet.AsNoTracking();
    public IQueryable<DetalleDespacho> DetallesDespacho => DetallesDespachoSet.AsNoTracking();
    public IQueryable<Devolucion> Devoluciones => DevolucionesSet.AsNoTracking();
    public IQueryable<DetalleDevolucion> DetallesDevolucion => DetallesDevolucionSet.AsNoTracking();

    public IQueryable<Medicamento> Medicamentos => MedicamentosSet.AsNoTracking();
    public IQueryable<Almacen> Almacenes => AlmacenesSet.AsNoTracking();
    public IQueryable<Lote> Lotes => LotesSet.AsNoTracking();
    public IQueryable<Existencia> Existencias => ExistenciasSet.AsNoTracking();
    public IQueryable<MovimientoInventario> MovimientosInventario => MovimientosInventarioSet.AsNoTracking();
    public IQueryable<BitacoraIntermodular> BitacoraIntermodular => BitacoraIntermodularSet.AsNoTracking();
    public IQueryable<CondicionAlmacenamiento> CondicionesAlmacenamiento => CondicionesAlmacenamientoSet.AsNoTracking();
    public IQueryable<AuditoriaInventario> AuditoriasInventario => AuditoriasInventarioSet.AsNoTracking();
    public IQueryable<DetalleAuditoriaInventario> DetallesAuditoriaInventario => DetallesAuditoriaInventarioSet.AsNoTracking();

    public IQueryable<ReaccionAdversa> ReaccionesAdversas => ReaccionesAdversasSet.AsNoTracking();
    public IQueryable<ReglaInteraccion> ReglasInteracciones => ReglasInteraccionesSet.AsNoTracking();
    public IQueryable<EvaluacionClinica> EvaluacionesClinicas => EvaluacionesClinicasSet.AsNoTracking();
    public IQueryable<ReglaDosisMaxima> ReglasDosisMaximas => ReglasDosisMaximasSet.AsNoTracking();
    public IQueryable<AlertaLasa> AlertasLasa => AlertasLasaSet.AsNoTracking();
    public IQueryable<AlternativaTerapeutica> AlternativasTerapeuticas => AlternativasTerapeuticasSet.AsNoTracking();

    public IQueryable<LibroControlRegistro> LibroControl => LibroControlSet.AsNoTracking();
    public IQueryable<Custodia> Custodias => CustodiasSet.AsNoTracking();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FarmaciaReadDbContext).Assembly);
    }
}
