using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farmacia.Dispensacion.Infrastructure.Persistence.Configurations;

public sealed class ReaccionAdversaConfiguration : IEntityTypeConfiguration<ReaccionAdversa>
{
    public void Configure(EntityTypeBuilder<ReaccionAdversa> builder)
    {
        builder.ToTable("reacciones_adversas", "validacion_clinica");
        builder.HasKey(x => x.ReaccionId);

        builder.Property(x => x.ReaccionId).HasColumnName("reaccion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.PacienteReferencia).HasColumnName("paciente_referencia").HasMaxLength(100).IsRequired();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.LoteId).HasColumnName("lote_id");
        builder.Property(x => x.RecetaId).HasColumnName("receta_id");
        builder.Property(x => x.DescripcionReaccion).HasColumnName("descripcion_reaccion").IsRequired();
        builder.Property(x => x.Gravedad).HasColumnName("gravedad").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Causalidad).HasColumnName("causalidad").HasMaxLength(30);
        builder.Property(x => x.Desenlace).HasColumnName("desenlace").HasMaxLength(50);
        builder.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReportadoPor).HasColumnName("reportado_por").HasMaxLength(100);
        builder.Property(x => x.ConfirmadoPor).HasColumnName("confirmado_por").HasMaxLength(100);
        builder.Property(x => x.FechaReporte).HasColumnName("fecha_reporte").IsRequired();
        builder.Property(x => x.FechaConfirmacion).HasColumnName("fecha_confirmacion");
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasIndex(x => x.Estado);

        builder.HasOne<Medicamento>()
            .WithMany()
            .HasForeignKey(x => x.MedicamentoId);

        builder.HasOne<Lote>()
            .WithMany()
            .HasForeignKey(x => x.LoteId)
            .IsRequired(false);
    }
}
