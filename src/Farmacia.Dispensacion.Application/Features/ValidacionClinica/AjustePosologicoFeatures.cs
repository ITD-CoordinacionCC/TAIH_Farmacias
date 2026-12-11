using System.Text.Json;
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

public sealed record LaboratoriosItem(
    decimal? Tfg,
    decimal? CreatininaSerica,
    decimal? Alt,
    decimal? Ast,
    decimal? BilirrubinaTotal,
    string? ChildPugh);

public sealed record AjustePosologicoResponse(
    string? FolioAjuste,
    string FolioReceta,
    string Estado,
    string OrigenLaboratorios,
    string FuncionRenal,
    string FuncionHepatica,
    LaboratoriosItem? Laboratorios,
    IReadOnlyList<SugerenciaAjusteDto> Sugerencias,
    string? Decision,
    string? DecididoPor,
    string? MotivoDecision,
    string FechaEvaluacion,
    bool EsRepetida = false);

/// <summary>
/// Command (CDU-12): obtiene TFG/creatinina y enzimas hepáticas del expediente (o de la petición) y sugiere el ajuste
/// de dosis de los medicamentos de una receta cuando hay disfunción.
/// </summary>
public sealed record EvaluarAjustePosologicoCommand(
    string FolioReceta,
    LaboratoriosItem? Laboratorios,
    string? EvaluadoPor) : ICommand<AjustePosologicoResponse>;

public sealed class EvaluarAjustePosologicoValidator : AbstractValidator<EvaluarAjustePosologicoCommand>
{
    public EvaluarAjustePosologicoValidator()
    {
        RuleFor(x => x.FolioReceta).NotEmpty().MaximumLength(80);
        RuleFor(x => x.EvaluadoPor).MaximumLength(100);
        When(x => x.Laboratorios is not null, () =>
        {
            RuleFor(x => x.Laboratorios!.Tfg).InclusiveBetween(0m, 200m).When(x => x.Laboratorios!.Tfg.HasValue);
            RuleFor(x => x.Laboratorios!.CreatininaSerica).InclusiveBetween(0m, 30m).When(x => x.Laboratorios!.CreatininaSerica.HasValue);
            RuleFor(x => x.Laboratorios!.Alt).GreaterThanOrEqualTo(0m).When(x => x.Laboratorios!.Alt.HasValue);
            RuleFor(x => x.Laboratorios!.Ast).GreaterThanOrEqualTo(0m).When(x => x.Laboratorios!.Ast.HasValue);
            RuleFor(x => x.Laboratorios!.BilirrubinaTotal).GreaterThanOrEqualTo(0m).When(x => x.Laboratorios!.BilirrubinaTotal.HasValue);
            RuleFor(x => x.Laboratorios!.ChildPugh)
                .Must(c => c is null || c.Trim().ToUpperInvariant() is "A" or "B" or "C")
                .WithMessage("childPugh debe ser A, B o C.");
        });
    }
}

public sealed class EvaluarAjustePosologicoHandler : IRequestHandler<EvaluarAjustePosologicoCommand, AjustePosologicoResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IExpedienteClient _expediente;

    public EvaluarAjustePosologicoHandler(IWriteDbContext writeDb, IExpedienteClient expediente)
    {
        _writeDb = writeDb;
        _expediente = expediente;
    }

    public async Task<AjustePosologicoResponse> Handle(EvaluarAjustePosologicoCommand request, CancellationToken cancellationToken)
    {
        var folioReceta = request.FolioReceta.Trim();
        var receta = await _writeDb.Recetas
            .Include(r => r.Detalles)
            .FirstOrDefaultAsync(r => r.Folio == folioReceta, cancellationToken)
            ?? throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe una receta con folio '{folioReceta}'.");

        // 1. Laboratorios: los de la petición tienen prioridad; si no vienen, se piden a Expediente (EXP-1).
        LaboratoriosItem? labs;
        string origen;
        if (request.Laboratorios is not null)
        {
            labs = request.Laboratorios;
            origen = OrigenLaboratorios.Peticion;
        }
        else
        {
            var exp = await _expediente.ObtenerLaboratoriosAsync(receta.PacienteReferencia, cancellationToken);
            labs = exp.Encontrado
                ? new LaboratoriosItem(exp.Tfg, exp.CreatininaSerica, exp.Alt, exp.Ast, exp.BilirrubinaTotal, exp.ChildPugh)
                : null;
            origen = !exp.Encontrado ? OrigenLaboratorios.NoDisponible : exp.Simulado ? OrigenLaboratorios.Simulado : OrigenLaboratorios.Expediente;
        }

        var ahora = DateTimeOffset.UtcNow;
        var clinicos = new LaboratoriosClinicos(
            labs?.Tfg, labs?.CreatininaSerica, labs?.Alt, labs?.Ast, labs?.BilirrubinaTotal, labs?.ChildPugh);
        var renal = AjustePosologicoHelper.ClasificarRenal(clinicos);
        var hepatica = AjustePosologicoHelper.ClasificarHepatica(clinicos);

        // Sin ningún valor con qué clasificar no se puede afirmar que la dosis esté bien: Expediente puede
        // responder con los datos del paciente pero sin laboratorios.
        if (renal == FuncionOrganica.SinDatos && hepatica == FuncionOrganica.SinDatos)
        {
            return new AjustePosologicoResponse(
                null, folioReceta, EstadoAjustePosologico.SinDatos, origen, renal, hepatica,
                null, [], null, null, null, ContratoNormalizer.FormatearFechaHora(ahora));
        }

        // 2. Sugerencias para los medicamentos de la receta.
        var medIds = receta.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var catalogo = await _writeDb.Medicamentos
            .Where(m => medIds.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);

        var recetados = receta.Detalles
            .Where(d => catalogo.ContainsKey(d.MedicamentoId))
            .Select(d => new MedicamentoRecetado(
                catalogo[d.MedicamentoId].ClaveInstitucional,
                catalogo[d.MedicamentoId].DenominacionGenerica,
                d.Dosis,
                d.Frecuencia))
            .ToList();

        var sugerencias = AjustePosologicoHelper.Sugerir(recetados, clinicos);
        if (sugerencias.Count == 0)
        {
            return new AjustePosologicoResponse(
                null, folioReceta, EstadoAjustePosologico.SinAjuste, origen, renal, hepatica, labs, [], null, null, null,
                ContratoNormalizer.FormatearFechaHora(ahora));
        }

        // 3. Se registra la sugerencia pendiente de decisión del farmacéutico.
        var folio = ContratoNormalizer.GenerarFolio("AJP");
        var respuesta = new AjustePosologicoResponse(
            folio, folioReceta, EstadoAjustePosologico.PendienteDecision, origen, renal, hepatica, labs, sugerencias,
            null, null, null, ContratoNormalizer.FormatearFechaHora(ahora));

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            _writeDb.EvaluacionesClinicas.Add(new EvaluacionClinica
            {
                RecetaId = receta.RecetaId,
                PacienteReferencia = receta.PacienteReferencia,
                Resultado = ResultadoEvaluacionClinica.Pendiente,
                DosisValidada = false,
                ViaValidada = true,
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folio)}[AJUSTE_POSOLOGICO] "
                                + string.Join(" | ", sugerencias.Select(s => s.Recomendacion)),
                EvaluadoPor = string.IsNullOrWhiteSpace(request.EvaluadoPor) ? "MOTOR_AJUSTE_POSOLOGICO" : request.EvaluadoPor.Trim(),
                FechaEvaluacion = ahora
            });

            // Detalle completo (laboratorios, sugerencias y luego la decisión) para consulta y auditoría.
            var registro = BitacoraHelper.Crear(
                "FAR", "FAR", TipoOperacionBitacora.AjustePosologico, folio, null,
                observaciones: ContratoNormalizer.ConstruirMarcaFolio(folio));
            registro.Detalle = AjusteSerializer.Escribir(respuesta);
            _writeDb.BitacoraIntermodular.Add(registro);
            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return respuesta;
    }
}

/// <summary>
/// Command (CDU-12): el farmacéutico registra si acepta o rechaza la sugerencia de ajuste.
/// </summary>
public sealed record DecidirAjustePosologicoCommand(
    string FolioAjuste,
    string Decision,
    string PersonalUuid,
    string? Motivo) : ICommand<AjustePosologicoResponse>;

public sealed class DecidirAjustePosologicoValidator : AbstractValidator<DecidirAjustePosologicoCommand>
{
    public DecidirAjustePosologicoValidator()
    {
        RuleFor(x => x.FolioAjuste).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Decision).NotEmpty()
            .Must(d => d is not null && d.Trim().ToUpperInvariant() is DecisionAjustePosologico.Aceptada or DecisionAjustePosologico.Rechazada)
            .WithMessage("decision debe ser ACEPTADA o RECHAZADA.");
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100)
            .WithMessage("personalUuid del farmacéutico que decide es obligatorio.");
        RuleFor(x => x.Motivo).NotEmpty()
            .When(x => x.Decision?.Trim().ToUpperInvariant() == DecisionAjustePosologico.Rechazada)
            .WithMessage("motivo es obligatorio al rechazar la sugerencia.");
        RuleFor(x => x.Motivo).MaximumLength(1000);
    }
}

public sealed class DecidirAjustePosologicoHandler : IRequestHandler<DecidirAjustePosologicoCommand, AjustePosologicoResponse>
{
    private readonly IWriteDbContext _writeDb;

    public DecidirAjustePosologicoHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<AjustePosologicoResponse> Handle(DecidirAjustePosologicoCommand request, CancellationToken cancellationToken)
    {
        var folio = request.FolioAjuste.Trim();
        var decision = request.Decision.Trim().ToUpperInvariant();
        var registro = await _writeDb.BitacoraIntermodular
            .FirstOrDefaultAsync(b => b.TipoOperacion == TipoOperacionBitacora.AjustePosologico && b.ReferenciaId == folio, cancellationToken)
            ?? throw new NotFoundException("AJUSTE_NO_ENCONTRADO", $"No existe un ajuste posológico con folio '{folio}'.");

        var actual = AjusteSerializer.Leer(registro.Detalle);
        if (actual.Decision is not null)
        {
            if (actual.Decision == decision)
            {
                return actual with { EsRepetida = true };
            }

            throw new BusinessRuleException(
                "AJUSTE_YA_DECIDIDO",
                $"El ajuste '{folio}' ya fue {actual.Decision.ToLowerInvariant()} y no admite otra decisión.");
        }

        var marca = ContratoNormalizer.ConstruirMarcaFolio(folio);
        var evaluacion = await _writeDb.EvaluacionesClinicas
            .FirstOrDefaultAsync(e => e.Observaciones != null && e.Observaciones.Contains(marca), cancellationToken);

        var aceptada = decision == DecisionAjustePosologico.Aceptada;
        var responsable = request.PersonalUuid.Trim();
        var motivo = string.IsNullOrWhiteSpace(request.Motivo) ? null : request.Motivo.Trim();
        var actualizado = actual with
        {
            Estado = aceptada ? EstadoAjustePosologico.Aceptado : EstadoAjustePosologico.Rechazado,
            Decision = decision,
            DecididoPor = responsable,
            MotivoDecision = motivo
        };

        if (evaluacion is not null)
        {
            evaluacion.Resultado = aceptada ? ResultadoEvaluacionClinica.Aprobada : ResultadoEvaluacionClinica.Rechazada;
            evaluacion.DosisValidada = aceptada;
            evaluacion.EvaluadoPor = responsable;
            evaluacion.Observaciones += $" Decisión: {decision}" + (motivo is null ? string.Empty : $" ({motivo})");
            evaluacion.FechaEvaluacion = DateTimeOffset.UtcNow;
        }

        registro.Detalle = AjusteSerializer.Escribir(actualizado);
        registro.Acuse = true;
        registro.FechaAcuse = DateTimeOffset.UtcNow;
        await _writeDb.SaveChangesAsync(cancellationToken);

        return actualizado;
    }
}

/// <summary>
/// Query (CDU-12): consulta una sugerencia de ajuste posológico con su decisión.
/// </summary>
public sealed record ConsultarAjustePosologicoQuery(string FolioAjuste) : IQuery<AjustePosologicoResponse>;

public sealed class ConsultarAjustePosologicoValidator : AbstractValidator<ConsultarAjustePosologicoQuery>
{
    public ConsultarAjustePosologicoValidator()
    {
        RuleFor(x => x.FolioAjuste).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarAjustePosologicoHandler : IRequestHandler<ConsultarAjustePosologicoQuery, AjustePosologicoResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarAjustePosologicoHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<AjustePosologicoResponse> Handle(ConsultarAjustePosologicoQuery request, CancellationToken cancellationToken)
    {
        var folio = request.FolioAjuste.Trim();
        var registro = await _readDb.BitacoraIntermodular
            .FirstOrDefaultAsync(b => b.TipoOperacion == TipoOperacionBitacora.AjustePosologico && b.ReferenciaId == folio, cancellationToken)
            ?? throw new NotFoundException("AJUSTE_NO_ENCONTRADO", $"No existe un ajuste posológico con folio '{folio}'.");

        return AjusteSerializer.Leer(registro.Detalle);
    }
}

internal static class AjusteSerializer
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static string Escribir(AjustePosologicoResponse ajuste) => JsonSerializer.Serialize(ajuste with { EsRepetida = false }, JsonOpts);

    public static AjustePosologicoResponse Leer(string? detalle) =>
        (string.IsNullOrWhiteSpace(detalle) ? null : JsonSerializer.Deserialize<AjustePosologicoResponse>(detalle, JsonOpts))
        ?? throw new BusinessRuleException("AJUSTE_ILEGIBLE", "El registro del ajuste posológico no tiene un detalle válido.", 500);
}
