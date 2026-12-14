using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Recetas.Commands.ConfirmarEntrega;

/// <summary>
/// Command para confirmar la entrega física en ventanilla de una receta previamente alistada (CDU-04).
/// </summary>
public sealed record ConfirmarEntregaCommand(
    string FolioReceta,
    string? AuxiliarPersonalUuid = null,
    string? Observaciones = null,
    string? PacienteUuidConfirmado = null,
    bool IdentidadConfirmada = false) : ICommand<ConfirmarEntregaResponse>;

public sealed record ConfirmarEntregaResponse(
    string FolioReceta,
    string EstadoReceta,
    string EstadoDispensacion,
    int PiezasEntregadas,
    string FechaEntrega,
    bool EsRepetida);

public sealed class ConfirmarEntregaValidator : AbstractValidator<ConfirmarEntregaCommand>
{
    public ConfirmarEntregaValidator()
    {
        RuleFor(x => x.FolioReceta)
            .NotEmpty().WithMessage("El folioReceta es obligatorio.")
            .MaximumLength(80);
        RuleFor(x => x.PacienteUuidConfirmado).NotEmpty()
            .When(x => x.IdentidadConfirmada)
            .WithMessage("Debe identificar al paciente confirmado en ventanilla.");
        RuleFor(x => x.IdentidadConfirmada).Equal(true)
            .WithMessage("El auxiliar debe confirmar la identidad del paciente antes de entregar.");
    }
}

public sealed class ConfirmarEntregaHandler : IRequestHandler<ConfirmarEntregaCommand, ConfirmarEntregaResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IMemoryCache _cache;

    public ConfirmarEntregaHandler(IWriteDbContext writeDb, IMemoryCache cache)
    {
        _writeDb = writeDb;
        _cache = cache;
    }

    public async Task<ConfirmarEntregaResponse> Handle(
        ConfirmarEntregaCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioReceta.Trim();
        var receta = await _writeDb.Recetas
            .Include(r => r.Detalles)
            .ThenInclude(d => d.Vales)
            .Include(r => r.Dispensaciones)
            .ThenInclude(dp => dp.Detalles)
            .FirstOrDefaultAsync(r => r.Folio == folio, cancellationToken);

        if (receta is null)
        {
            throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe una receta con folio '{folio}'.");
        }

        if (!string.Equals(receta.PacienteReferencia, request.PacienteUuidConfirmado?.Trim(), StringComparison.Ordinal))
        {
            throw new BusinessRuleException(
                "IDENTIDAD_PACIENTE_NO_COINCIDE",
                "El paciente confirmado en ventanilla no coincide con el paciente de la receta.",
                403);
        }

        // Idempotencia si ya fue entregada por completo previamente
        var pendienteAlistada = receta.Dispensaciones
            .Where(d => d.Estado is EstadoDispensacion.ListaParaRecoger or EstadoDispensacion.ParcialConVale or EstadoDispensacion.EnProceso)
            .OrderByDescending(d => d.DispensacionId)
            .FirstOrDefault();

        if (pendienteAlistada is null && receta.Estado == EstadoReceta.Entregada)
        {
            var ultimaEntrega = receta.Dispensaciones
                .OrderByDescending(d => d.DispensacionId)
                .FirstOrDefault();

            return new ConfirmarEntregaResponse(
                FolioReceta: receta.Folio,
                EstadoReceta: receta.Estado,
                EstadoDispensacion: ultimaEntrega?.Estado ?? EstadoDispensacion.Entregada,
                PiezasEntregadas: ultimaEntrega?.Detalles.Sum(x => x.Cantidad) ?? 0,
                FechaEntrega: ContratoNormalizer.FormatearFechaHora(ultimaEntrega?.FechaEntrega ?? DateTimeOffset.UtcNow),
                EsRepetida: true);
        }

        if (pendienteAlistada is null)
        {
            throw new BusinessRuleException(
                "ESTADO_INVALIDO_ENTREGA",
                $"La receta '{folio}' en estado '{receta.Estado}' no tiene un alistamiento pendiente por entregar.");
        }

        var ahora = DateTimeOffset.UtcNow;
        var totalPiezas = 0;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var detalle in pendienteAlistada.Detalles)
            {
                await InventarioPepsHelper.ConfirmarSalidaDeReservaAsync(
                    _writeDb,
                    detalle.LoteId,
                    detalle.AlmacenId,
                    detalle.Cantidad,
                    receta.Folio,
                    "Entrega física en ventanilla (CDU-04)",
                    request.AuxiliarPersonalUuid,
                    ahora,
                    ct);

                totalPiezas += detalle.Cantidad;
            }

            pendienteAlistada.Estado = EstadoDispensacion.Entregada;
            pendienteAlistada.FechaEntrega = ahora;
            pendienteAlistada.AuxiliarReferencia = string.IsNullOrWhiteSpace(request.AuxiliarPersonalUuid)
                ? pendienteAlistada.AuxiliarReferencia
                : request.AuxiliarPersonalUuid.Trim();

            if (!string.IsNullOrWhiteSpace(request.Observaciones))
            {
                pendienteAlistada.Observaciones = request.Observaciones.Trim();
            }

            var tieneValesPendientes = receta.Detalles.SelectMany(d => d.Vales).Any(v => v.Estado == EstadoVale.Pendiente);
            var tieneResurtidosPendientes = receta.EsResurtible && receta.NumeroResurtidos < receta.MaximoResurtidos;

            if (!tieneValesPendientes && !tieneResurtidosPendientes)
            {
                receta.Estado = EstadoReceta.Entregada;
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        var medicamentoIds = receta.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var claves = await _writeDb.Medicamentos
            .Where(m => medicamentoIds.Contains(m.MedicamentoId))
            .Select(m => m.ClaveInstitucional)
            .ToListAsync(cancellationToken);

        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

        return new ConfirmarEntregaResponse(
            FolioReceta: receta.Folio,
            EstadoReceta: receta.Estado,
            EstadoDispensacion: pendienteAlistada.Estado,
            PiezasEntregadas: totalPiezas,
            FechaEntrega: ContratoNormalizer.FormatearFechaHora(ahora),
            EsRepetida: false);
    }
}
