using System.Globalization;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.Despachos;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.ReaccionesAdversas;

/// <summary>
/// Command FAR-11 (CDU-14): registra una sospecha de reacción adversa a medicamento (SRAM).
/// </summary>
public sealed record RegistrarReaccionAdversaCommand(
    string ModuloOrigen,
    string FolioReferencia,
    string PacienteUuid,
    string? PersonalUuid,
    string ClaveMedicamento,
    string? NumeroLote,
    string Gravedad,
    string DescripcionClinica,
    DateTime? FechaIncidente,
    string? Desenlace = null) : ICommand<RegistrarReaccionAdversaResponse>;

public sealed record RegistrarReaccionAdversaResponse(
    string FolioSram,
    string Estado,
    bool EsRepetida);

public sealed class RegistrarReaccionAdversaValidator : AbstractValidator<RegistrarReaccionAdversaCommand>
{
    public RegistrarReaccionAdversaValidator()
    {
        RuleFor(x => x.ModuloOrigen).NotEmpty().Must(ContratoNormalizer.EsModuloValido)
            .WithMessage("moduloOrigen no es un código de módulo válido.");
        RuleFor(x => x.FolioReferencia).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PacienteUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).MaximumLength(80);
        RuleFor(x => x.Gravedad).NotEmpty()
            .Must(g => g is not null && GravedadReaccionAdversa.ValoresApi.Contains(g.Trim().ToUpperInvariant()))
            .WithMessage("gravedad debe ser LEVE, MODERADA, GRAVE o MORTAL.");
        RuleFor(x => x.DescripcionClinica).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.FechaIncidente)
            .Must(f => f is null || f.Value <= DateTime.Now.AddMinutes(5))
            .WithMessage("fechaIncidente no puede estar en el futuro.");
        RuleFor(x => x.Desenlace).MaximumLength(50);
    }
}

public sealed class RegistrarReaccionAdversaHandler
    : IRequestHandler<RegistrarReaccionAdversaCommand, RegistrarReaccionAdversaResponse>
{
    private readonly IWriteDbContext _writeDb;

    public RegistrarReaccionAdversaHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<RegistrarReaccionAdversaResponse> Handle(
        RegistrarReaccionAdversaCommand request,
        CancellationToken cancellationToken)
    {
        var modulo = ContratoNormalizer.NormalizarModulo(request.ModuloOrigen);
        var marcaReferencia = ContratoNormalizer.ConstruirMarcaReferencia(modulo, request.FolioReferencia);

        // Regla de pedidos repetidos (sección 7 del contrato): mismo moduloOrigen + folioReferencia => mismo folio.
        var existente = await _writeDb.ReaccionesAdversas
            .FirstOrDefaultAsync(r => r.Observaciones != null && r.Observaciones.Contains(marcaReferencia), cancellationToken);

        if (existente is not null)
        {
            var folioPrevio = ContratoNormalizer.ExtraerFolioDeObservaciones(existente.Observaciones)
                              ?? $"FAR-SRAM-{existente.ReaccionId:D6}";
            return new RegistrarReaccionAdversaResponse(
                folioPrevio,
                EstadoReaccionAdversa.AApiDesdeBd(existente.Estado),
                true);
        }

        var clave = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
        var medicamento = await _writeDb.Medicamentos
            .FirstOrDefaultAsync(m => m.ClaveInstitucional == clave && m.Activo, cancellationToken)
            ?? throw new NotFoundException(
                "MEDICAMENTO_NO_ENCONTRADO",
                $"No existe medicamento activo con clave '{clave}'.");

        var numeroLote = string.IsNullOrWhiteSpace(request.NumeroLote) ? null : request.NumeroLote.Trim();
        long? loteId = null;
        if (numeroLote is not null)
        {
            loteId = await _writeDb.Lotes
                .Where(l => l.MedicamentoId == medicamento.MedicamentoId && l.NumeroLote == numeroLote)
                .Select(l => (long?)l.LoteId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var gravedadApi = request.Gravedad.Trim().ToUpperInvariant();
        var folioSram = ContratoNormalizer.GenerarFolio("SRAM");
        var pacienteUuid = request.PacienteUuid.Trim();
        var personalUuid = string.IsNullOrWhiteSpace(request.PersonalUuid) ? null : request.PersonalUuid.Trim();

        var observaciones = ContratoNormalizer.ConstruirMarcaFolio(folioSram) + marcaReferencia;
        if (numeroLote is not null)
        {
            // El lote puede no existir en el inventario de Farmacia; se conserva tal como lo reportó el módulo.
            observaciones += $"[LOTE:{numeroLote}]";
        }

        if (request.FechaIncidente is { } fechaIncidente)
        {
            observaciones += $"[FECHA_INC:{fechaIncidente.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}]";
        }

        var reaccion = new ReaccionAdversa
        {
            PacienteReferencia = pacienteUuid,
            MedicamentoId = medicamento.MedicamentoId,
            LoteId = loteId,
            DescripcionReaccion = request.DescripcionClinica.Trim(),
            Gravedad = GravedadReaccionAdversa.ABdDesdeApi(gravedadApi),
            Desenlace = string.IsNullOrWhiteSpace(request.Desenlace) ? null : request.Desenlace.Trim(),
            Estado = EstadoReaccionAdversa.Sospecha,
            ReportadoPor = personalUuid,
            FechaReporte = DateTimeOffset.UtcNow,
            Observaciones = observaciones
        };

        var detalleEvento = new
        {
            folioSram,
            moduloOrigen = modulo,
            folioReferencia = request.FolioReferencia.Trim(),
            pacienteUuid,
            claveMedicamento = clave,
            numeroLote,
            gravedad = gravedadApi
        };

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            _writeDb.ReaccionesAdversas.Add(reaccion);

            // Evento para farmacovigilancia interna de Farmacia.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                modulo, "FAR", TipoOperacionBitacora.SramRegistrada, folioSram, detalleEvento,
                acuse: true));

            // Vínculo con el expediente del paciente: queda pendiente hasta que Expediente publique EXP-2.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR", "EXP", TipoOperacionBitacora.SramVinculoExpediente, folioSram, detalleEvento,
                observaciones: "PENDIENTE: EXP-2 (propuesta de FAR) sin endpoint publicado."));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return new RegistrarReaccionAdversaResponse(folioSram, EstadoReaccionAdversa.EnEvaluacion, false);
    }
}

/// <summary>
/// Respuesta FAR-12 (CDU-14) con los campos exactos del contrato.
/// </summary>
public sealed record ReaccionAdversaResponse(
    string FolioSram,
    string PacienteUuid,
    string ClaveMedicamento,
    string? NumeroLote,
    string Gravedad,
    string? Causalidad,
    string Estado);

/// <summary>
/// Query FAR-12 (CDU-14): consulta el resultado de evaluación de una SRAM en la réplica de lectura.
/// </summary>
public sealed record ConsultarReaccionAdversaQuery(string FolioSram) : IQuery<ReaccionAdversaResponse>;

public sealed class ConsultarReaccionAdversaValidator : AbstractValidator<ConsultarReaccionAdversaQuery>
{
    public ConsultarReaccionAdversaValidator()
    {
        RuleFor(x => x.FolioSram).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarReaccionAdversaHandler
    : IRequestHandler<ConsultarReaccionAdversaQuery, ReaccionAdversaResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarReaccionAdversaHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<ReaccionAdversaResponse> Handle(
        ConsultarReaccionAdversaQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioSram.Trim();
        var marcaFolio = ContratoNormalizer.ConstruirMarcaFolio(folio);

        var reaccion = await _readDb.ReaccionesAdversas
            .FirstOrDefaultAsync(r => r.Observaciones != null && r.Observaciones.Contains(marcaFolio), cancellationToken)
            ?? throw new NotFoundException("SRAM_NO_ENCONTRADA", $"No existe una SRAM con folio '{folio}'.");

        return await ReaccionAdversaMapper.ARespuestaAsync(_readDb, reaccion, folio, cancellationToken);
    }
}

/// <summary>
/// Command interno (CDU-14): el farmacéutico registra la evaluación de causalidad y cierra la SRAM.
/// </summary>
public sealed record EvaluarReaccionAdversaCommand(
    string FolioSram,
    string Estado,
    string? Causalidad,
    string? PersonalUuid,
    string? Observaciones) : ICommand<EvaluarReaccionAdversaResponse>;

public sealed record EvaluarReaccionAdversaResponse(
    string FolioSram,
    string Estado,
    string? Causalidad,
    bool EsRepetida);

public sealed class EvaluarReaccionAdversaValidator : AbstractValidator<EvaluarReaccionAdversaCommand>
{
    public EvaluarReaccionAdversaValidator()
    {
        RuleFor(x => x.FolioSram).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Estado).NotEmpty()
            .Must(e => e is not null && e.Trim().ToUpperInvariant() is EstadoReaccionAdversa.Confirmada or EstadoReaccionAdversa.Descartada)
            .WithMessage("estado debe ser CONFIRMADA o DESCARTADA.");
        RuleFor(x => x.Causalidad)
            .Must(c => c is null || CausalidadReaccionAdversa.Valores.Contains(c.Trim().ToUpperInvariant()))
            .WithMessage("causalidad debe ser CIERTA, PROBABLE, POSIBLE, IMPROBABLE, CONDICIONAL o NO_CLASIFICABLE.");
        RuleFor(x => x.Causalidad).NotEmpty()
            .When(x => x.Estado?.Trim().ToUpperInvariant() == EstadoReaccionAdversa.Confirmada)
            .WithMessage("causalidad es obligatoria para confirmar una SRAM.");
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class EvaluarReaccionAdversaHandler
    : IRequestHandler<EvaluarReaccionAdversaCommand, EvaluarReaccionAdversaResponse>
{
    private readonly IWriteDbContext _writeDb;

    public EvaluarReaccionAdversaHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<EvaluarReaccionAdversaResponse> Handle(
        EvaluarReaccionAdversaCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioSram.Trim();
        var marcaFolio = ContratoNormalizer.ConstruirMarcaFolio(folio);
        var estado = request.Estado.Trim().ToUpperInvariant();
        var causalidad = string.IsNullOrWhiteSpace(request.Causalidad)
            ? null
            : request.Causalidad.Trim().ToUpperInvariant();

        var reaccion = await _writeDb.ReaccionesAdversas
            .FirstOrDefaultAsync(r => r.Observaciones != null && r.Observaciones.Contains(marcaFolio), cancellationToken)
            ?? throw new NotFoundException("SRAM_NO_ENCONTRADA", $"No existe una SRAM con folio '{folio}'.");

        if (reaccion.Estado is EstadoReaccionAdversa.Confirmada or EstadoReaccionAdversa.Descartada)
        {
            if (reaccion.Estado == estado && reaccion.Causalidad == causalidad)
            {
                return new EvaluarReaccionAdversaResponse(folio, reaccion.Estado, reaccion.Causalidad, true);
            }

            throw new BusinessRuleException(
                "SRAM_YA_EVALUADA",
                $"La SRAM '{folio}' ya fue evaluada como {reaccion.Estado} y no admite otra evaluación.");
        }

        var ahora = DateTimeOffset.UtcNow;
        reaccion.Estado = estado;
        reaccion.Causalidad = causalidad;
        reaccion.ConfirmadoPor = string.IsNullOrWhiteSpace(request.PersonalUuid) ? null : request.PersonalUuid.Trim();
        reaccion.FechaConfirmacion = ahora;
        if (!string.IsNullOrWhiteSpace(request.Observaciones))
        {
            reaccion.Observaciones += $" Evaluación: {request.Observaciones.Trim()}";
        }

        var detalle = new { folioSram = folio, estado, causalidad, pacienteUuid = reaccion.PacienteReferencia };

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR", "FAR", TipoOperacionBitacora.SramEvaluada, folio, detalle, acuse: true));

            if (estado == EstadoReaccionAdversa.Confirmada)
            {
                // Registro oficial de la SRAM confirmada en el expediente: pendiente hasta que exista EXP-2.
                _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                    "FAR", "EXP", TipoOperacionBitacora.SramVinculoExpediente, folio, detalle,
                    observaciones: "PENDIENTE: EXP-2 (propuesta de FAR) sin endpoint publicado."));
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return new EvaluarReaccionAdversaResponse(folio, estado, causalidad, false);
    }
}

internal static class ReaccionAdversaMapper
{
    public static async Task<ReaccionAdversaResponse> ARespuestaAsync(
        IReadDbContext readDb,
        ReaccionAdversa reaccion,
        string folio,
        CancellationToken cancellationToken)
    {
        var clave = await readDb.Medicamentos
            .Where(m => m.MedicamentoId == reaccion.MedicamentoId)
            .Select(m => m.ClaveInstitucional)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        string? numeroLote = null;
        if (reaccion.LoteId is { } loteId)
        {
            numeroLote = await readDb.Lotes
                .Where(l => l.LoteId == loteId)
                .Select(l => l.NumeroLote)
                .FirstOrDefaultAsync(cancellationToken);
        }

        numeroLote ??= CrearDespachoHospitalarioHandler.ExtraerMarca(reaccion.Observaciones, "[LOTE:");

        return new ReaccionAdversaResponse(
            FolioSram: folio,
            PacienteUuid: reaccion.PacienteReferencia,
            ClaveMedicamento: clave,
            NumeroLote: numeroLote,
            Gravedad: GravedadReaccionAdversa.AApiDesdeBd(reaccion.Gravedad),
            Causalidad: reaccion.Causalidad,
            Estado: EstadoReaccionAdversa.AApiDesdeBd(reaccion.Estado));
    }
}
