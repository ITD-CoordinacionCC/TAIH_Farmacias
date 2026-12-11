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

public sealed class ReglaInteraccionConfiguration : IEntityTypeConfiguration<ReglaInteraccion>
{
    public void Configure(EntityTypeBuilder<ReglaInteraccion> builder)
    {
        builder.ToTable("reglas_interacciones", "validacion_clinica");
        builder.HasKey(x => x.ReglaInteraccionId);

        builder.Property(x => x.ReglaInteraccionId).HasColumnName("regla_interaccion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.MedicamentoInteractuanteId).HasColumnName("medicamento_interactuante_id").IsRequired();
        builder.Property(x => x.NivelSeveridad).HasColumnName("nivel_severidad").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Descripcion).HasColumnName("descripcion").IsRequired();
        builder.Property(x => x.Recomendacion).HasColumnName("recomendacion");
        builder.Property(x => x.Activa).HasColumnName("activa").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasOne<Medicamento>()
            .WithMany()
            .HasForeignKey(x => x.MedicamentoId);

        builder.HasOne<Medicamento>()
            .WithMany()
            .HasForeignKey(x => x.MedicamentoInteractuanteId);
    }
}

public sealed class EvaluacionClinicaConfiguration : IEntityTypeConfiguration<EvaluacionClinica>
{
    public void Configure(EntityTypeBuilder<EvaluacionClinica> builder)
    {
        builder.ToTable("evaluaciones_clinicas", "validacion_clinica");
        builder.HasKey(x => x.EvaluacionId);

        builder.Property(x => x.EvaluacionId).HasColumnName("evaluacion_id").ValueGeneratedOnAdd();
        builder.Property(x => x.RecetaId).HasColumnName("receta_id").IsRequired();
        builder.Property(x => x.PacienteReferencia).HasColumnName("paciente_referencia").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Resultado).HasColumnName("resultado").HasMaxLength(25).IsRequired();
        builder.Property(x => x.InteraccionesDetectadas).HasColumnName("interacciones_detectadas").IsRequired();
        builder.Property(x => x.DuplicidadesDetectadas).HasColumnName("duplicidades_detectadas").IsRequired();
        builder.Property(x => x.AlertasLasaDetectadas).HasColumnName("alertas_lasa_detectadas").IsRequired();
        builder.Property(x => x.DosisValidada).HasColumnName("dosis_validada").IsRequired();
        builder.Property(x => x.ViaValidada).HasColumnName("via_validada").IsRequired();
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.EvaluadoPor).HasColumnName("evaluado_por").HasMaxLength(100);
        builder.Property(x => x.FechaEvaluacion).HasColumnName("fecha_evaluacion").IsRequired();
    }
}

public sealed class ReglaDosisMaximaConfiguration : IEntityTypeConfiguration<ReglaDosisMaxima>
{
    public void Configure(EntityTypeBuilder<ReglaDosisMaxima> builder)
    {
        builder.ToTable("reglas_dosis_maximas", "validacion_clinica");
        builder.HasKey(x => x.ReglaDosisId);

        builder.Property(x => x.ReglaDosisId).HasColumnName("regla_dosis_id").ValueGeneratedOnAdd();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.GrupoEtario).HasColumnName("grupo_etario").HasMaxLength(50).IsRequired();
        builder.Property(x => x.DosisMaxima).HasColumnName("dosis_maxima").HasPrecision(12, 4).IsRequired();
        builder.Property(x => x.UnidadMedida).HasColumnName("unidad_medida").HasMaxLength(30).IsRequired();
        builder.Property(x => x.PeriodoReferencia).HasColumnName("periodo_referencia").HasMaxLength(50);
        builder.Property(x => x.Observaciones).HasColumnName("observaciones");
        builder.Property(x => x.Activa).HasColumnName("activa").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasOne<Medicamento>().WithMany().HasForeignKey(x => x.MedicamentoId);
    }
}

public sealed class AlertaLasaConfiguration : IEntityTypeConfiguration<AlertaLasa>
{
    public void Configure(EntityTypeBuilder<AlertaLasa> builder)
    {
        builder.ToTable("alertas_lasa", "validacion_clinica");
        builder.HasKey(x => x.AlertaLasaId);

        builder.Property(x => x.AlertaLasaId).HasColumnName("alerta_lasa_id").ValueGeneratedOnAdd();
        builder.Property(x => x.MedicamentoId).HasColumnName("medicamento_id").IsRequired();
        builder.Property(x => x.MedicamentoSimilarId).HasColumnName("medicamento_similar_id").IsRequired();
        builder.Property(x => x.TipoSimilitud).HasColumnName("tipo_similitud").HasMaxLength(30).IsRequired();
        builder.Property(x => x.Descripcion).HasColumnName("descripcion").IsRequired();
        builder.Property(x => x.MedidaPrevencion).HasColumnName("medida_prevencion");
        builder.Property(x => x.Activa).HasColumnName("activa").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();

        builder.HasOne<Medicamento>().WithMany().HasForeignKey(x => x.MedicamentoId);
        builder.HasOne<Medicamento>().WithMany().HasForeignKey(x => x.MedicamentoSimilarId);
    }
}

public sealed class AlternativaTerapeuticaConfiguration : IEntityTypeConfiguration<AlternativaTerapeutica>
{
    public void Configure(EntityTypeBuilder<AlternativaTerapeutica> builder)
    {
        builder.ToTable("alternativas_terapeuticas", "validacion_clinica");
        builder.HasKey(x => x.AlternativaId);
        builder.Property(x => x.AlternativaId).HasColumnName("alternativa_id").ValueGeneratedOnAdd();
        builder.Property(x => x.MedicamentoOrigenId).HasColumnName("medicamento_origen_id").IsRequired();
        builder.Property(x => x.MedicamentoAlternativoId).HasColumnName("medicamento_alternativo_id").IsRequired();
        builder.Property(x => x.Justificacion).HasColumnName("justificacion").IsRequired();
        builder.Property(x => x.RequiereAutorizacionMedica).HasColumnName("requiere_autorizacion_medica").IsRequired();
        builder.Property(x => x.Activa).HasColumnName("activa").IsRequired();
        builder.Property(x => x.FechaRegistro).HasColumnName("fecha_registro").IsRequired();
        builder.HasOne<Medicamento>().WithMany().HasForeignKey(x => x.MedicamentoOrigenId);
        builder.HasOne<Medicamento>().WithMany().HasForeignKey(x => x.MedicamentoAlternativoId);
    }
}
