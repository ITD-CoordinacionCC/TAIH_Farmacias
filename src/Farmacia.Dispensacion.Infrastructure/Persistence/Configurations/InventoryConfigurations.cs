using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farmacia.Dispensacion.Infrastructure.Persistence.Configurations;

public sealed class MedicamentoConfiguration : IEntityTypeConfiguration<Medicamento>
{
    public void Configure(EntityTypeBuilder<Medicamento> builder)
    {
        builder.ToTable("medicamentos", "inventario");
        builder.HasKey(x => x.MedicamentoId);

        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").ValueGeneratedOnAdd();
        builder.Property(x => x.ClaveInstitucional).HasColumnName("clave_institucional").HasMaxLength(14).IsRequired();
        builder.Property(x => x.DenominacionGenerica).HasColumnName("denominacion_generica").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Concentracion).HasColumnName("concentracion").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Presentacion).HasColumnName("presentacion").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ViasAdministracion).HasColumnName("vias_administracion").IsRequired();
        builder.Property(x => x.GrupoTerapeutico).HasColumnName("grupo_terapeutico").HasMaxLength(100);
        builder.Property(x => x.FraccionControlada).HasColumnName("fraccion_controlada").HasMaxLength(10);
        builder.Property(x => x.RequiereRedFria).HasColumnName("requiere_red_fria").IsRequired();
        builder.Property(x => x.AltoRiesgo).HasColumnName("alto_riesgo").IsRequired();
        builder.Property(x => x.Activo).HasColumnName("activo").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasIndex(x => x.ClaveInstitucional).IsUnique();
    }
}

public sealed class AlmacenConfiguration : IEntityTypeConfiguration<Almacen>
{
    public void Configure(EntityTypeBuilder<Almacen> builder)
    {
        builder.ToTable("almacenes", "inventario");
        builder.HasKey(x => x.AlmacenId);

        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").ValueGeneratedOnAdd();
        builder.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Ubicacion).HasColumnName("ubicacion").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Descripcion).HasColumnName("descripcion");
        builder.Property(x => x.Activo).HasColumnName("activo").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasIndex(x => new { x.Nombre, x.Ubicacion }).IsUnique();
    }
}

public sealed class LoteConfiguration : IEntityTypeConfiguration<Lote>
{
    public void Configure(EntityTypeBuilder<Lote> builder)
    {
        builder.ToTable("lotes", "inventario");
        builder.HasKey(x => x.LoteId);

        builder.Property(x => x.LoteId).HasColumnName("lote_id").ValueGeneratedOnAdd();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.NumeroLote).HasColumnName("numero_lote").HasMaxLength(80).IsRequired();
        builder.Property(x => x.FechaFabricacion).HasColumnName("fecha_fabricacion");
        builder.Property(x => x.FechaCaducidad).HasColumnName("fecha_caducidad").IsRequired();
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(x => x.TemperaturaArriboC).HasColumnName("temperatura_arribo_c").HasPrecision(5, 2);
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasIndex(x => new { x.MedicamentoId, x.NumeroLote }).IsUnique();
        builder.HasOne(x => x.Medicamento)
            .WithMany(m => m.Lotes)
            .HasForeignKey(x => x.MedicamentoId);
    }
}

public sealed class ExistenciaConfiguration : IEntityTypeConfiguration<Existencia>
{
    public void Configure(EntityTypeBuilder<Existencia> builder)
    {
        builder.ToTable("existencias", "inventario");
        builder.HasKey(x => x.ExistenciaId);

        builder.Property(x => x.ExistenciaId).HasColumnName("existencia_id").ValueGeneratedOnAdd();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.CantidadExistente).HasColumnName("cantidad_existente").IsRequired();
        builder.Property(x => x.CantidadReservada).HasColumnName("cantidad_reservada").IsRequired();
        builder.Property(x => x.CantidadMinima).HasColumnName("cantidad_minima").IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken().IsRequired();
        builder.Property(x => x.UbicacionFisica).HasColumnName("ubicacion_fisica").HasMaxLength(100);
        builder.Property(x => x.FechaActualizacion).HasColumnName("fecha_actualizacion").IsRequired();

        builder.Ignore(x => x.CantidadDisponible);
        builder.HasIndex(x => new { x.LoteId, x.AlmacenId }).IsUnique();

        builder.HasOne(x => x.Lote)
            .WithMany(l => l.Existencias)
            .HasForeignKey(x => x.LoteId);

        builder.HasOne(x => x.Almacen)
            .WithMany(a => a.Existencias)
            .HasForeignKey(x => x.AlmacenId);
    }
}

public sealed class MovimientoInventarioConfiguration : IEntityTypeConfiguration<MovimientoInventario>
{
    public void Configure(EntityTypeBuilder<MovimientoInventario> builder)
    {
        builder.ToTable("movimientos_inventario", "inventario");
        builder.HasKey(x => x.MovimientoId);

        builder.Property(x => x.MovimientoId).HasColumnName("movimiento_id").ValueGeneratedOnAdd();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.TipoMovimiento).HasColumnName("tipo_movimiento").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(100);
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.FechaMovimiento).HasColumnName("fecha_movimiento").IsRequired();
    }
}

public sealed class BitacoraIntermodularConfiguration : IEntityTypeConfiguration<BitacoraIntermodular>
{
    public void Configure(EntityTypeBuilder<BitacoraIntermodular> builder)
    {
        builder.ToTable("bitacora_intermodular", "inventario");
        builder.HasKey(x => x.BitacoraId);

        builder.Property(x => x.BitacoraId).HasColumnName("bitacora_id").ValueGeneratedOnAdd();
        builder.Property(x => x.ModuloOrigen).HasColumnName("modulo_origen").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ModuloDestino).HasColumnName("modulo_destino").HasMaxLength(100).IsRequired();
        builder.Property(x => x.TipoOperacion).HasColumnName("tipo_operacion").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ReferenciaId).HasColumnName("referencia_id").HasMaxLength(100);
        builder.Property(x => x.Detalle).HasColumnName("detalle");
        builder.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(x => x.Acuse).HasColumnName("acuse").IsRequired();
        builder.Property(x => x.FechaAcuse).HasColumnName("fecha_acuse");
        builder.Property(x => x.AcusePor).HasColumnName("acuse_por").HasMaxLength(100);
        builder.Property(x => x.EstadoEnvio).HasColumnName("estado_envio").HasMaxLength(20);
        builder.Property(x => x.FechaTransito).HasColumnName("fecha_transito");
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasIndex(x => x.Fecha);
    }
}

public sealed class AuditoriaInventarioConfiguration : IEntityTypeConfiguration<AuditoriaInventario>
{
    public void Configure(EntityTypeBuilder<AuditoriaInventario> builder)
    {
        builder.ToTable("auditorias_inventario", "inventario");
        builder.HasKey(x => x.AuditoriaId);
        builder.Property(x => x.AuditoriaId).HasColumnName("auditoria_id").ValueGeneratedOnAdd();
        builder.Property(x => x.Folio).HasColumnName("folio").HasMaxLength(80).IsRequired();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.UbicacionFisica).HasColumnName("ubicacion_fisica").HasMaxLength(100);
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreadoPor).HasColumnName("creado_por").HasMaxLength(100);
        builder.Property(x => x.FechaInicio).HasColumnName("fecha_inicio").IsRequired();
        builder.Property(x => x.FechaCierre).HasColumnName("fecha_cierre");
        builder.HasIndex(x => x.Folio).IsUnique();
        builder.HasOne<Almacen>().WithMany().HasForeignKey(x => x.AlmacenId);
        builder.HasMany(x => x.Detalles).WithOne(x => x.Auditoria).HasForeignKey(x => x.AuditoriaId);
    }
}

public sealed class DetalleAuditoriaInventarioConfiguration : IEntityTypeConfiguration<DetalleAuditoriaInventario>
{
    public void Configure(EntityTypeBuilder<DetalleAuditoriaInventario> builder)
    {
        builder.ToTable("detalles_auditoria_inventario", "inventario");
        builder.HasKey(x => x.DetalleAuditoriaId);
        builder.Property(x => x.DetalleAuditoriaId).HasColumnName("detalle_auditoria_id").ValueGeneratedOnAdd();
        builder.Property(x => x.AuditoriaId).HasColumnName("auditoria_id").IsRequired();
        builder.Property(x => x.ExistenciaId).HasColumnName("existencia_id").IsRequired();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.CantidadTeorica).HasColumnName("cantidad_teorica").IsRequired();
        builder.Property(x => x.CantidadFisica).HasColumnName("cantidad_fisica");
        builder.Property(x => x.Diferencia).HasColumnName("diferencia");
        builder.Property(x => x.Justificacion).HasColumnName("justificacion");
        builder.HasIndex(x => new { x.AuditoriaId, x.ExistenciaId }).IsUnique();
        builder.HasOne(x => x.Lote).WithMany().HasForeignKey(x => x.LoteId);
        builder.HasOne(x => x.Existencia).WithMany().HasForeignKey(x => x.ExistenciaId);
    }
}

public sealed class CondicionAlmacenamientoConfiguration : IEntityTypeConfiguration<CondicionAlmacenamiento>
{
    public void Configure(EntityTypeBuilder<CondicionAlmacenamiento> builder)
    {
        builder.ToTable("condiciones_almacenamiento", "inventario");
        builder.HasKey(x => x.LecturaId);

        builder.Property(x => x.LecturaId).HasColumnName("lectura_id").ValueGeneratedOnAdd();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.Temperatura).HasColumnName("temperatura").HasPrecision(5, 2);
        builder.Property(x => x.Humedad).HasColumnName("humedad").HasPrecision(5, 2);
        builder.Property(x => x.Iluminacion).HasColumnName("iluminacion").HasPrecision(8, 2);
        builder.Property(x => x.FechaHora).HasColumnName("fecha_hora").IsRequired();
        builder.Property(x => x.OrigenSensor).HasColumnName("origen_sensor").HasMaxLength(100);
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasIndex(x => new { x.AlmacenId, x.FechaHora });

        builder.HasOne(x => x.Almacen)
            .WithMany()
            .HasForeignKey(x => x.AlmacenId);
    }
}
