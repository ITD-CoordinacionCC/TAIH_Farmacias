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

public sealed record PartidaValidacionClinicaItem(string ClaveMedicamento);

/// <summary>
/// Command analítico/no bloqueante para detectar interacciones medicamentosas y duplicidades (Issue #11).
/// </summary>
public sealed record EvaluarInteraccionesCommand(
    string PacienteUuid,
    string? FolioReceta,
    string? EvaluadoPor,
    IReadOnlyList<PartidaValidacionClinicaItem> Partidas) : ICommand<EvaluarInteraccionesResponse>;

public sealed record EvaluarInteraccionesResponse(
    string PacienteUuid,
    string? FolioReceta,
    string Resultado,
    bool TieneAlertas,
    IReadOnlyList<AlertaInteraccionDto> Interacciones,
    IReadOnlyList<AlertaDuplicidadDto> Duplicidades,
    IReadOnlyList<string> ObservacionesClinicas,
    string FechaEvaluacion);

public sealed class EvaluarInteraccionesValidator : AbstractValidator<EvaluarInteraccionesCommand>
{
    public EvaluarInteraccionesValidator()
    {
        RuleFor(x => x.PacienteUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Partidas).NotEmpty().WithMessage("Debe proporcionar al menos un medicamento en partidas.");
        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento)
                .NotEmpty()
                .Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("Cada claveMedicamento debe tener entre 12 y 14 dígitos.");
        });
    }
}

public sealed class EvaluarInteraccionesHandler
    : IRequestHandler<EvaluarInteraccionesCommand, EvaluarInteraccionesResponse>
{
    private readonly IWriteDbContext _writeDb;

    public EvaluarInteraccionesHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<EvaluarInteraccionesResponse> Handle(
        EvaluarInteraccionesCommand request,
        CancellationToken cancellationToken)
    {
        var clavesOrdenadas = request.Partidas
            .Select(p => ContratoNormalizer.NormalizarClave(p.ClaveMedicamento))
            .ToList();

        var clavesUnicas = clavesOrdenadas.Distinct().ToList();
        var meds = await _writeDb.Medicamentos
            .Where(m => clavesUnicas.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);

        foreach (var clave in clavesUnicas)
        {
            if (!meds.ContainsKey(clave))
            {
                throw new NotFoundException(
                    "MEDICAMENTO_NO_ENCONTRADO",
                    $"La clave institucional '{clave}' no existe o está inactiva.");
            }
        }

        long? recetaId = null;
        string? folioNormalizado = string.IsNullOrWhiteSpace(request.FolioReceta) ? null : request.FolioReceta.Trim();
        if (folioNormalizado is not null)
        {
            var receta = await _writeDb.Recetas
                .FirstOrDefaultAsync(r => r.Folio == folioNormalizado, cancellationToken);
            recetaId = receta?.RecetaId;
        }

        var medIdsOrdenados = clavesOrdenadas.Select(c => meds[c].MedicamentoId).ToList();
        var analisis = await InteraccionesClinicasHelper.AnalizarAsync(
            _writeDb,
            request.PacienteUuid.Trim(),
            medIdsOrdenados,
            recetaId,
            cancellationToken);

        var ahora = DateTimeOffset.UtcNow;
        var resultado = analisis.TieneAlertas
            ? ResultadoEvaluacionClinica.RequiereRevision
            : ResultadoEvaluacionClinica.Aprobada;

        if (recetaId.HasValue)
        {
            _writeDb.EvaluacionesClinicas.Add(new EvaluacionClinica
            {
                RecetaId = recetaId.Value,
                PacienteReferencia = request.PacienteUuid.Trim(),
                Resultado = resultado,
                InteraccionesDetectadas = analisis.Interacciones.Count > 0,
                DuplicidadesDetectadas = analisis.Duplicidades.Count > 0,
                AlertasLasaDetectadas = false,
                DosisValidada = false,
                ViaValidada = true,
                Observaciones = analisis.MensajesResumen.Count > 0
                    ? string.Join(" | ", analisis.MensajesResumen)
                    : "Sin interacciones ni duplicidades detectadas.",
                EvaluadoPor = string.IsNullOrWhiteSpace(request.EvaluadoPor) ? "MOTOR_INTERACCIONES" : request.EvaluadoPor.Trim(),
                FechaEvaluacion = ahora
            });

            await _writeDb.SaveChangesAsync(cancellationToken);
        }

        return new EvaluarInteraccionesResponse(
            PacienteUuid: request.PacienteUuid.Trim(),
            FolioReceta: folioNormalizado,
            Resultado: resultado,
            TieneAlertas: analisis.TieneAlertas,
            Interacciones: analisis.Interacciones,
            Duplicidades: analisis.Duplicidades,
            ObservacionesClinicas: analisis.MensajesResumen,
            FechaEvaluacion: ContratoNormalizer.FormatearFechaHora(ahora));
    }
}

public sealed record EvaluacionClinicaResumenDto(
    string FolioReceta,
    string PacienteUuid,
    string Resultado,
    bool InteraccionesDetectadas,
    bool DuplicidadesDetectadas,
    string? Observaciones,
    string? EvaluadoPor,
    string FechaEvaluacion);

public sealed record ConsultarEvaluacionesRecetaQuery(string FolioReceta)
    : IQuery<IReadOnlyList<EvaluacionClinicaResumenDto>>;

public sealed class ConsultarEvaluacionesRecetaValidator : AbstractValidator<ConsultarEvaluacionesRecetaQuery>
{
    public ConsultarEvaluacionesRecetaValidator()
    {
        RuleFor(x => x.FolioReceta).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarEvaluacionesRecetaHandler
    : IRequestHandler<ConsultarEvaluacionesRecetaQuery, IReadOnlyList<EvaluacionClinicaResumenDto>>
{
    private readonly IReadDbContext _readDb;

    public ConsultarEvaluacionesRecetaHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<EvaluacionClinicaResumenDto>> Handle(
        ConsultarEvaluacionesRecetaQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioReceta.Trim();
        var receta = await _readDb.Recetas
            .FirstOrDefaultAsync(r => r.Folio == folio, cancellationToken);

        if (receta is null)
        {
            throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe una receta con folio '{folio}'.");
        }

        var evaluaciones = await _readDb.EvaluacionesClinicas
            .Where(e => e.RecetaId == receta.RecetaId)
            .OrderByDescending(e => e.EvaluacionId)
            .ToListAsync(cancellationToken);

        return evaluaciones
            .Select(e => new EvaluacionClinicaResumenDto(
                FolioReceta: receta.Folio,
                PacienteUuid: e.PacienteReferencia,
                Resultado: e.Resultado,
                InteraccionesDetectadas: e.InteraccionesDetectadas,
                DuplicidadesDetectadas: e.DuplicidadesDetectadas,
                Observaciones: e.Observaciones,
                EvaluadoPor: e.EvaluadoPor,
                FechaEvaluacion: ContratoNormalizer.FormatearFechaHora(e.FechaEvaluacion)))
            .ToList();
    }
}

public sealed record ReglaInteraccionDto(
    string ClaveMedicamentoA,
    string NombreMedicamentoA,
    string ClaveMedicamentoB,
    string NombreMedicamentoB,
    string Severidad,
    string Descripcion,
    string? Recomendacion,
    bool Activa,
    long Id = 0);

public sealed record ListarReglasInteraccionesQuery : IQuery<IReadOnlyList<ReglaInteraccionDto>>;

public sealed class ListarReglasInteraccionesHandler
    : IRequestHandler<ListarReglasInteraccionesQuery, IReadOnlyList<ReglaInteraccionDto>>
{
    private readonly IReadDbContext _readDb;

    public ListarReglasInteraccionesHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<ReglaInteraccionDto>> Handle(
        ListarReglasInteraccionesQuery request,
        CancellationToken cancellationToken)
    {
        var reglas = await _readDb.ReglasInteracciones
            .Where(r => r.Activa)
            .OrderBy(r => r.ReglaInteraccionId)
            .ToListAsync(cancellationToken);

        var meds = await _readDb.Medicamentos
            .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);

        return reglas
            .Select(r =>
            {
                meds.TryGetValue(r.MedicamentoId, out var medA);
                meds.TryGetValue(r.MedicamentoInteractuanteId, out var medB);
                return new ReglaInteraccionDto(
                    ClaveMedicamentoA: medA?.ClaveInstitucional ?? r.MedicamentoId.ToString(),
                    NombreMedicamentoA: medA?.DenominacionGenerica ?? "N/A",
                    ClaveMedicamentoB: medB?.ClaveInstitucional ?? r.MedicamentoInteractuanteId.ToString(),
                    NombreMedicamentoB: medB?.DenominacionGenerica ?? "N/A",
                    Severidad: r.NivelSeveridad,
                    Descripcion: r.Descripcion,
                    Recomendacion: r.Recomendacion,
                    Activa: r.Activa,
                    Id: r.ReglaInteraccionId);
            })
            .ToList();
    }
}
