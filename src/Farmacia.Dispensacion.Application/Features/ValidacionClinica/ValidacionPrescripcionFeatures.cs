using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.ValidacionClinica;

public sealed record PartidaPrescripcionItem(
    string ClaveMedicamento,
    string? Dosis,
    string? ViaAdministracion,
    int? FrecuenciaHoras);

/// <summary>
/// Command (CDU-11): valida dosis máxima por grupo etario, vía según la presentación y emite las alertas visuales
/// críticas de alto riesgo y LASA. Si se indica una receta existente, guarda la evaluación clínica.
/// </summary>
public sealed record ValidarPrescripcionCommand(
    string? PacienteUuid,
    string? FolioReceta,
    string? GrupoEtario,
    string? EvaluadoPor,
    IReadOnlyList<PartidaPrescripcionItem> Partidas) : ICommand<ValidarPrescripcionResponse>;

public sealed record ValidarPrescripcionResponse(
    string? FolioReceta,
    string GrupoEtario,
    string Resultado,
    bool DosisValidada,
    bool ViaValidada,
    bool AlertasLasaDetectadas,
    IReadOnlyList<AlertaPrescripcionDto> Alertas,
    IReadOnlyList<string> ObservacionesClinicas,
    string FechaEvaluacion);

public sealed class ValidarPrescripcionValidator : AbstractValidator<ValidarPrescripcionCommand>
{
    public ValidarPrescripcionValidator()
    {
        RuleFor(x => x.PacienteUuid).MaximumLength(100);
        RuleFor(x => x.FolioReceta).MaximumLength(80);
        RuleFor(x => x.EvaluadoPor).MaximumLength(100);
        RuleFor(x => x.GrupoEtario)
            .Must(g => g is null || GrupoEtario.Valores.Contains(g.Trim().ToUpperInvariant()))
            .WithMessage("grupoEtario debe ser ADULTO, PEDIATRICO o GERIATRICO.");
        RuleFor(x => x.Partidas).NotEmpty().WithMessage("Debe proporcionar al menos un medicamento en partidas.");
        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("claveMedicamento no tiene el formato institucional.");
            p.RuleFor(x => x.Dosis).MaximumLength(100);
            p.RuleFor(x => x.ViaAdministracion).MaximumLength(80);
            p.RuleFor(x => x.FrecuenciaHoras).GreaterThan(0).When(x => x.FrecuenciaHoras.HasValue);
        });
    }
}

public sealed class ValidarPrescripcionHandler : IRequestHandler<ValidarPrescripcionCommand, ValidarPrescripcionResponse>
{
    private readonly IWriteDbContext _writeDb;

    public ValidarPrescripcionHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<ValidarPrescripcionResponse> Handle(ValidarPrescripcionCommand request, CancellationToken cancellationToken)
    {
        var grupo = string.IsNullOrWhiteSpace(request.GrupoEtario) ? GrupoEtario.Adulto : request.GrupoEtario.Trim().ToUpperInvariant();
        var partidas = request.Partidas
            .Select(p => p with { ClaveMedicamento = ContratoNormalizer.NormalizarClave(p.ClaveMedicamento) })
            .ToList();

        var claves = partidas.Select(p => p.ClaveMedicamento).Distinct().ToList();
        var meds = await _writeDb.Medicamentos
            .Where(m => claves.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);

        var faltante = claves.FirstOrDefault(c => !meds.ContainsKey(c));
        if (faltante is not null)
        {
            throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", $"La clave institucional '{faltante}' no existe o está inactiva.");
        }

        var validacion = await ValidacionPrescripcionHelper.ValidarAsync(
            _writeDb,
            partidas.Select(p => new PartidaPrescripcion(meds[p.ClaveMedicamento].MedicamentoId, p.Dosis, p.ViaAdministracion, p.FrecuenciaHoras)).ToList(),
            grupo,
            cancellationToken);

        var resultado = validacion.RequiereRevision ? ResultadoEvaluacionClinica.RequiereRevision : ResultadoEvaluacionClinica.Aprobada;
        var ahora = DateTimeOffset.UtcNow;
        var folio = string.IsNullOrWhiteSpace(request.FolioReceta) ? null : request.FolioReceta.Trim();

        if (folio is not null)
        {
            var receta = await _writeDb.Recetas.FirstOrDefaultAsync(r => r.Folio == folio, cancellationToken)
                         ?? throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe una receta con folio '{folio}'.");

            var criticas = validacion.Alertas.Where(a => a.Severidad == SeveridadAlertaPrescripcion.Critica).Select(a => a.Mensaje).ToList();
            _writeDb.EvaluacionesClinicas.Add(new EvaluacionClinica
            {
                RecetaId = receta.RecetaId,
                PacienteReferencia = string.IsNullOrWhiteSpace(request.PacienteUuid) ? receta.PacienteReferencia : request.PacienteUuid.Trim(),
                Resultado = resultado,
                AlertasLasaDetectadas = validacion.AlertasLasaDetectadas,
                DosisValidada = validacion.DosisValidada,
                ViaValidada = validacion.ViaValidada,
                Observaciones = criticas.Count > 0 ? string.Join(" | ", criticas) : "Sin alertas de prescripción.",
                EvaluadoPor = string.IsNullOrWhiteSpace(request.EvaluadoPor) ? "MOTOR_PRESCRIPCION" : request.EvaluadoPor.Trim(),
                FechaEvaluacion = ahora
            });
            await _writeDb.SaveChangesAsync(cancellationToken);
        }

        return new ValidarPrescripcionResponse(
            folio,
            grupo,
            resultado,
            validacion.DosisValidada,
            validacion.ViaValidada,
            validacion.AlertasLasaDetectadas,
            validacion.Alertas,
            validacion.MensajesFlujo,
            ContratoNormalizer.FormatearFechaHora(ahora));
    }
}
