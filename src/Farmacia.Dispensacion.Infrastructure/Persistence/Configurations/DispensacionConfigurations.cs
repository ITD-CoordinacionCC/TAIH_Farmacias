using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farmacia.Dispensacion.Infrastructure.Persistence.Configurations;

public sealed class ValidacionDerechoConfiguration : IEntityTypeConfiguration<ValidacionDerecho>
{
    public void Configure(EntityTypeBuilder<ValidacionDerecho> builder)
    {
        builder.ToTable("validaciones_derecho", "dispensacion");
        builder.HasKey(x => x.ValidacionId);

        builder.Property(x => x.ValidacionId).HasColumnName("validacion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.PacienteReferencia).HasColumnName("paciente_referencia").HasMaxLength(100).IsRequired();
        builder.Property(x => x.NssCurp).HasColumnName("nss_curp").HasMaxLength(30).IsRequired();
        builder.Property(x => x.CedulaTrabajoSocial).HasColumnName("cedula_trabajo_social").HasMaxLength(50);
        builder.Property(x => x.DerechoVigente).HasColumnName("derecho_vigente").IsRequired();
        builder.Property(x => x.Resultado).HasColumnName("resultado").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.FechaValidacion).HasColumnName("fecha_validacion").IsRequired();
        builder.Property(x => x.UsuarioReferencia).HasColumnName("usuario_referencia").HasMaxLength(100);
    }
}

public sealed class RecetaConfiguration : IEntityTypeConfiguration<Receta>
{
    public void Configure(EntityTypeBuilder<Receta> builder)
    {
        builder.ToTable("recetas", "dispensacion");
        builder.HasKey(x => x.RecetaId);

        builder.Property(x => x.RecetaId).HasColumnName("receta_id").ValueGeneratedOnAdd();
        builder.Property(x => x.Folio).HasColumnName("folio").HasMaxLength(80).IsRequired();
        builder.Property(x => x.PacienteReferencia).HasColumnName("paciente_referencia").HasMaxLength(100).IsRequired();
        builder.Property(x => x.MedicoCedula).HasColumnName("medico_cedula").HasMaxLength(50).IsRequired();
        builder.Property(x => x.FechaPrescripcion).HasColumnName("fecha_prescripcion").IsRequired();
        builder.Property(x => x.FechaVigencia).HasColumnName("fecha_vigencia").IsRequired();
        builder.Property(x => x.Origen).HasColumnName("origen").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(30).IsRequired();
        builder.Property(x => x.EsResurtible).HasColumnName("es_resurtible").IsRequired();
        builder.Property(x => x.NumeroResurtidos).HasColumnName("numero_resurtidos").IsRequired();
        builder.Property(x => x.MaximoResurtidos).HasColumnName("maximo_resurtidos").IsRequired();
        builder.Property(x => x.IntervaloResurtidoDias).HasColumnName("intervalo_resurtido_dias").HasDefaultValue(30).IsRequired();
        builder.Property(x => x.FechaSiguienteResurtido).HasColumnName("fecha_siguiente_resurtido");
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasIndex(x => x.Folio).IsUnique();
    }
}

public sealed class DetalleRecetaConfiguration : IEntityTypeConfiguration<DetalleReceta>
{
    public void Configure(EntityTypeBuilder<DetalleReceta> builder)
    {
        builder.ToTable("detalles_receta", "dispensacion");
        builder.HasKey(x => x.DetalleRecetaId);

        builder.Property(x => x.DetalleRecetaId).HasColumnName("detalle_receta_id").ValueGeneratedOnAdd();
        builder.Property(x => x.RecetaId).HasColumnName("receta_id").IsRequired();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.Dosis).HasColumnName("dosis").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ViaAdministracion).HasColumnName("via_administracion").HasMaxLength(80).IsRequired();
        builder.Property(x => x.Frecuencia).HasColumnName("frecuencia").HasMaxLength(100);
        builder.Property(x => x.DuracionDias).HasColumnName("duracion_dias");
        builder.Property(x => x.CantidadPrescrita).HasColumnName("cantidad_prescrita").IsRequired();
        builder.Property(x => x.CantidadDispensada).HasColumnName("cantidad_dispensada").IsRequired();
        builder.Property(x => x.Indicaciones).HasColumnName("indicaciones");

        builder.HasOne(x => x.Receta)
            .WithMany(r => r.Detalles)
            .HasForeignKey(x => x.RecetaId);
    }
}

public sealed class DispensacionConfiguration : IEntityTypeConfiguration<DispensacionRegistro>
{
    public void Configure(EntityTypeBuilder<DispensacionRegistro> builder)
    {
        builder.ToTable("dispensaciones", "dispensacion");
        builder.HasKey(x => x.DispensacionId);

        builder.Property(x => x.DispensacionId).HasColumnName("dispensacion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.RecetaId).HasColumnName("receta_id").IsRequired();
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(30).IsRequired();
        builder.Property(x => x.AuxiliarReferencia).HasColumnName("auxiliar_referencia").HasMaxLength(100);
        builder.Property(x => x.FechaAlistamiento).HasColumnName("fecha_alistamiento");
        builder.Property(x => x.FechaEntrega).HasColumnName("fecha_entrega");
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasOne(x => x.Receta)
            .WithMany(r => r.Dispensaciones)
            .HasForeignKey(x => x.RecetaId);
    }
}

public sealed class DetalleDispensacionConfiguration : IEntityTypeConfiguration<DetalleDispensacion>
{
    public void Configure(EntityTypeBuilder<DetalleDispensacion> builder)
    {
        builder.ToTable("detalles_dispensacion", "dispensacion");
        builder.HasKey(x => x.DetalleDispensacionId);

        builder.Property(x => x.DetalleDispensacionId).HasColumnName("detalle_dispensacion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.DispensacionId).HasColumnName("dispensacion_id").IsRequired();
        builder.Property(x => x.DetalleRecetaId).HasColumnName("detalle_receta_id").IsRequired();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasOne(x => x.Dispensacion)
            .WithMany(d => d.Detalles)
            .HasForeignKey(x => x.DispensacionId);
    }
}

public sealed class ValeConfiguration : IEntityTypeConfiguration<Vale>
{
    public void Configure(EntityTypeBuilder<Vale> builder)
    {
        builder.ToTable("vales", "dispensacion");
        builder.HasKey(x => x.ValeId);

        builder.Property(x => x.ValeId).HasColumnName("vale_id").ValueGeneratedOnAdd();
        builder.Property(x => x.Folio).HasColumnName("folio").HasMaxLength(80).IsRequired();
        builder.Property(x => x.CodigoBarras).HasColumnName("codigo_barras").HasMaxLength(150).IsRequired();
        builder.Property(x => x.DetalleRecetaId).HasColumnName("detalle_receta_id").IsRequired();
        builder.Property(x => x.CantidadPendiente).HasColumnName("cantidad_pendiente").IsRequired();
        builder.Property(x => x.FechaEmision).HasColumnName("fecha_emision").IsRequired();
        builder.Property(x => x.FechaVigencia).HasColumnName("fecha_vigencia").IsRequired();
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasIndex(x => x.Folio).IsUnique();
        builder.HasIndex(x => x.CodigoBarras).IsUnique();

        builder.HasOne(x => x.DetalleReceta)
            .WithMany(d => d.Vales)
            .HasForeignKey(x => x.DetalleRecetaId);
    }
}

public sealed class CanjeValeConfiguration : IEntityTypeConfiguration<CanjeVale>
{
    public void Configure(EntityTypeBuilder<CanjeVale> builder)
    {
        builder.ToTable("canjes_vales", "dispensacion");
        builder.HasKey(x => x.CanjeId);

        builder.Property(x => x.CanjeId).HasColumnName("canje_id").ValueGeneratedOnAdd();
        builder.Property(x => x.ValeId).HasColumnName("vale_id").IsRequired();
        builder.Property(x => x.DispensacionId).HasColumnName("dispensacion_id").IsRequired();
        builder.Property(x => x.CantidadEntregada).HasColumnName("cantidad_entregada").IsRequired();
        builder.Property(x => x.PersonalReferencia).HasColumnName("personal_referencia").HasMaxLength(100);
        builder.Property(x => x.FechaCanje).HasColumnName("fecha_canje").IsRequired();

        builder.HasOne(x => x.Vale)
            .WithMany(v => v.Canjes)
            .HasForeignKey(x => x.ValeId);
    }
}

public sealed class SolicitudUrgenteConfiguration : IEntityTypeConfiguration<SolicitudUrgente>
{
    public void Configure(EntityTypeBuilder<SolicitudUrgente> builder)
    {
        builder.ToTable("solicitudes_urgentes", "dispensacion");
        builder.HasKey(x => x.SolicitudUrgenteId);

        builder.Property(x => x.SolicitudUrgenteId).HasColumnName("solicitud_urgente_id").ValueGeneratedOnAdd();
        builder.Property(x => x.ReferenciaUrgencia).HasColumnName("referencia_urgencia").HasMaxLength(100).IsRequired();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.CantidadSolicitada).HasColumnName("cantidad_solicitada").IsRequired();
        builder.Property(x => x.Prioridad).HasColumnName("prioridad").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(25).IsRequired();
        builder.Property(x => x.SolicitanteReferencia).HasColumnName("solicitante_referencia").HasMaxLength(100);
        builder.Property(x => x.FechaSolicitud).HasColumnName("fecha_solicitud").IsRequired();
        builder.Property(x => x.FechaAtencion).HasColumnName("fecha_atencion");
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.PrecintoId).HasColumnName("precinto_id").HasMaxLength(80);
        builder.Property(x => x.FechaAperturaPrecinto).HasColumnName("fecha_apertura_precinto");
        builder.Property(x => x.EstadoConciliacion).HasColumnName("estado_conciliacion").HasMaxLength(20).HasDefaultValue("PENDIENTE").IsRequired();
        builder.Property(x => x.FechaConciliacion).HasColumnName("fecha_conciliacion");
        builder.Property(x => x.ConciliadoPor).HasColumnName("conciliado_por").HasMaxLength(100);
    }
}

public sealed class DespachoConfiguration : IEntityTypeConfiguration<Despacho>
{
    public void Configure(EntityTypeBuilder<Despacho> builder)
    {
        builder.ToTable("despachos", "dispensacion");
        builder.HasKey(x => x.DespachoId);

        builder.Property(x => x.DespachoId).HasColumnName("despacho_id").ValueGeneratedOnAdd();
        builder.Property(x => x.TipoDespacho).HasColumnName("tipo_despacho").HasMaxLength(30).IsRequired();
        builder.Property(x => x.Destino).HasColumnName("destino").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ReferenciaExterna).HasColumnName("referencia_externa").HasMaxLength(100);
        builder.Property(x => x.SolicitadoPor).HasColumnName("solicitado_por").HasMaxLength(100);
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(25).IsRequired();
        builder.Property(x => x.FechaSolicitud).HasColumnName("fecha_solicitud").IsRequired();
        builder.Property(x => x.FechaEntrega).HasColumnName("fecha_entrega");
        builder.Property(x => x.RecibidoPor).HasColumnName("recibido_por").HasMaxLength(100);
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.VentanaInicioUtc).HasColumnName("ventana_inicio_utc");
        builder.Property(x => x.VentanaFinUtc).HasColumnName("ventana_fin_utc");
        builder.Property(x => x.VersionOrdenes).HasColumnName("version_ordenes").HasMaxLength(100);
        builder.Property(x => x.TipoIntervencion).HasColumnName("tipo_intervencion").HasMaxLength(100);
        builder.Property(x => x.AnestesiologoUuid).HasColumnName("anestesiologo_uuid").HasMaxLength(100);
        builder.Property(x => x.ConsumoRealJson).HasColumnName("consumo_real_json");
        builder.Property(x => x.HojaConsumoReferencia).HasColumnName("hoja_consumo_referencia").HasMaxLength(100);
        builder.Property(x => x.EstadoConciliacionKit).HasColumnName("estado_conciliacion_kit").HasMaxLength(20).HasDefaultValue("PENDIENTE").IsRequired();
        builder.Property(x => x.FechaConciliacionKit).HasColumnName("fecha_conciliacion_kit");
        builder.Property(x => x.ConciliadoPorKit).HasColumnName("conciliado_por_kit").HasMaxLength(100);
    }
}

public sealed class DetalleDespachoConfiguration : IEntityTypeConfiguration<DetalleDespacho>
{
    public void Configure(EntityTypeBuilder<DetalleDespacho> builder)
    {
        builder.ToTable("detalles_despacho", "dispensacion");
        builder.HasKey(x => x.DetalleDespachoId);

        builder.Property(x => x.DetalleDespachoId).HasColumnName("detalle_despacho_id").ValueGeneratedOnAdd();
        builder.Property(x => x.DespachoId).HasColumnName("despacho_id").IsRequired();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasOne(x => x.Despacho)
            .WithMany(d => d.Detalles)
            .HasForeignKey(x => x.DespachoId);
    }
}

public sealed class DevolucionConfiguration : IEntityTypeConfiguration<Devolucion>
{
    public void Configure(EntityTypeBuilder<Devolucion> builder)
    {
        builder.ToTable("devoluciones", "dispensacion");
        builder.HasKey(x => x.DevolucionId);

        builder.Property(x => x.DevolucionId).HasColumnName("devolucion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.DispensacionId).HasColumnName("dispensacion_id");
        builder.Property(x => x.ReferenciaExterna).HasColumnName("referencia_externa").HasMaxLength(100);
        builder.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(x => x.RegistradoPor).HasColumnName("registrado_por").HasMaxLength(100);
        builder.Property(x => x.FechaDevolucion).HasColumnName("fecha_devolucion").IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
    }
}

public sealed class DetalleDevolucionConfiguration : IEntityTypeConfiguration<DetalleDevolucion>
{
    public void Configure(EntityTypeBuilder<DetalleDevolucion> builder)
    {
        builder.ToTable("detalles_devolucion", "dispensacion");
        builder.HasKey(x => x.DetalleDevolucionId);

        builder.Property(x => x.DetalleDevolucionId).HasColumnName("detalle_devolucion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.DevolucionId).HasColumnName("devolucion_id").IsRequired();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(x => x.Condicion).HasColumnName("condicion").HasMaxLength(30).IsRequired();
        builder.Property(x => x.ReincorporarInventario).HasColumnName("reincorporar_inventario").IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasOne(x => x.Devolucion)
            .WithMany(d => d.Detalles)
            .HasForeignKey(x => x.DevolucionId);
    }
}
