using Farmacia.Dispensacion.Domain.Entities.Controlados;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farmacia.Dispensacion.Infrastructure.Persistence.Configurations;

public sealed class LibroControlRegistroConfiguration : IEntityTypeConfiguration<LibroControlRegistro>
{
    public void Configure(EntityTypeBuilder<LibroControlRegistro> builder)
    {
        builder.ToTable("libro_control", "controlados");
        builder.HasKey(x => x.RegistroId);

        builder.Property(x => x.RegistroId).HasColumnName("registro_id").ValueGeneratedOnAdd();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
        builder.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        builder.Property(x => x.TipoRegistro).HasColumnName("tipo_registro").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(x => x.SaldoResultante).HasColumnName("saldo_resultante").IsRequired();
        builder.Property(x => x.DocumentoReferencia).HasColumnName("documento_referencia").HasMaxLength(100);
        builder.Property(x => x.ResponsableReferencia).HasColumnName("responsable_referencia").HasMaxLength(100).IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");

        builder.HasIndex(x => x.MedicamentoId);
        builder.HasIndex(x => x.FechaRegistro);

        builder.HasOne<Medicamento>().WithMany().HasForeignKey(x => x.MedicamentoId);
        builder.HasOne<Lote>().WithMany().HasForeignKey(x => x.LoteId);
        builder.HasOne<Almacen>().WithMany().HasForeignKey(x => x.AlmacenId);
    }
}
