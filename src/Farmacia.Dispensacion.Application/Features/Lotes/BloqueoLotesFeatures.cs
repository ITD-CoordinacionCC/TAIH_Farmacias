using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Lotes;

/// <summary>
/// Command interno (CDU-15): bloquea, retira o libera un lote por alerta sanitaria con efecto inmediato en todos los servicios.
/// </summary>
public sealed record CambiarEstadoLoteCommand(
    string ClaveMedicamento,
    string NumeroLote,
    string Accion,
    string Motivo,
    string? FolioAlertaSanitaria,
    string PersonalUuid) : ICommand<CambioEstadoLoteResponse>;

public sealed record UbicacionInmovilizadaItem(
    string Almacen,
    string? UbicacionFisica,
    int CantidadExistente,
    int CantidadReservada);

public sealed record CambioEstadoLoteResponse(
    string? FolioMovimiento,
    string ClaveMedicamento,
    string NumeroLote,
    string EstadoAnterior,
    string Estado,
    int PiezasInmovilizadas,
    int PiezasReservadasAfectadas,
    IReadOnlyList<UbicacionInmovilizadaItem> Ubicaciones,
    bool EsRepetida);

public sealed class CambiarEstadoLoteValidator : AbstractValidator<CambiarEstadoLoteCommand>
{
    public CambiarEstadoLoteValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Accion).NotEmpty()
            .Must(a => a is not null && AccionLote.Valores.Contains(a.Trim().ToUpperInvariant()))
            .WithMessage("accion debe ser BLOQUEAR, RETIRAR o LIBERAR.");
        RuleFor(x => x.Motivo).NotEmpty().MaximumLength(200);
        RuleFor(x => x.FolioAlertaSanitaria).MaximumLength(80);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100)
            .WithMessage("personalUuid del responsable es obligatorio.");
    }
}

public sealed class CambiarEstadoLoteHandler : IRequestHandler<CambiarEstadoLoteCommand, CambioEstadoLoteResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IMemoryCache _cache;

    public CambiarEstadoLoteHandler(IWriteDbContext writeDb, IMemoryCache cache)
    {
        _writeDb = writeDb;
        _cache = cache;
    }

    public async Task<CambioEstadoLoteResponse> Handle(CambiarEstadoLoteCommand request, CancellationToken cancellationToken)
    {
        var accion = request.Accion.Trim().ToUpperInvariant();
        var (medicamento, lote) = await LoteLookupHelper.ObtenerAsync(
            _writeDb, request.ClaveMedicamento, request.NumeroLote, cancellationToken);

        var estadoAnterior = lote.Estado;
        var estadoNuevo = accion switch
        {
            AccionLote.Bloquear => EstadoLote.Bloqueado,
            AccionLote.Retirar => EstadoLote.Retirado,
            _ => EstadoLote.Activo
        };

        var tipoOperacion = accion switch
        {
            AccionLote.Bloquear => TipoOperacionBitacora.BloqueoLote,
            AccionLote.Retirar => TipoOperacionBitacora.RetiroLote,
            _ => TipoOperacionBitacora.LiberacionLote
        };

        var referencia = $"{medicamento.ClaveInstitucional}:{lote.NumeroLote}";
        var ubicaciones = await _writeDb.Existencias
            .Where(e => e.LoteId == lote.LoteId && e.CantidadExistente > 0)
            .Select(e => new UbicacionInmovilizadaItem(
                e.Almacen != null ? e.Almacen.Nombre : string.Empty,
                e.UbicacionFisica,
                e.CantidadExistente,
                e.CantidadReservada))
            .ToListAsync(cancellationToken);

        var piezas = ubicaciones.Sum(u => u.CantidadExistente);
        var reservadas = ubicaciones.Sum(u => u.CantidadReservada);

        if (estadoAnterior == estadoNuevo)
        {
            // Misma acción sobre un lote que ya está en ese estado: se responde lo que ya existía.
            var marca = await _writeDb.BitacoraIntermodular
                .Where(b => b.TipoOperacion == tipoOperacion && b.ReferenciaId == referencia && b.ModuloDestino == "FAR")
                .OrderByDescending(b => b.BitacoraId)
                .Select(b => b.Observaciones)
                .FirstOrDefaultAsync(cancellationToken);

            return new CambioEstadoLoteResponse(
                ContratoNormalizer.ExtraerFolioDeObservaciones(marca),
                medicamento.ClaveInstitucional, lote.NumeroLote, estadoAnterior, estadoNuevo, piezas, reservadas, ubicaciones, true);
        }

        if (estadoAnterior == EstadoLote.Retirado)
        {
            throw new BusinessRuleException("LOTE_RETIRADO", $"El lote '{lote.NumeroLote}' ya fue retirado; el retiro es definitivo.");
        }

        if (accion == AccionLote.Liberar && estadoAnterior != EstadoLote.Bloqueado)
        {
            throw new BusinessRuleException("LOTE_NO_BLOQUEADO", $"Solo se puede liberar un lote BLOQUEADO; el lote está {estadoAnterior}.");
        }

        var folio = ContratoNormalizer.GenerarFolio("BLQ");
        var detalle = new
        {
            folio,
            claveMedicamento = medicamento.ClaveInstitucional,
            numeroLote = lote.NumeroLote,
            accion,
            estadoAnterior,
            estado = estadoNuevo,
            motivo = request.Motivo.Trim(),
            folioAlertaSanitaria = request.FolioAlertaSanitaria?.Trim(),
            responsable = request.PersonalUuid.Trim(),
            piezasInmovilizadas = piezas,
            ubicaciones
        };

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            lote.Estado = estadoNuevo;

            // Registro de la inmovilización física (o su liberación) con el responsable.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR", "FAR", tipoOperacion, referencia, detalle,
                observaciones: ContratoNormalizer.ConstruirMarcaFolio(folio),
                acuse: true));

            if (accion is AccionLote.Bloquear or AccionLote.Retirar)
            {
                // Aviso a Almacén para el retiro o canje del lote: pendiente hasta acordar su endpoint.
                _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                    "FAR", "ALM", tipoOperacion, referencia, detalle,
                    observaciones: $"{ContratoNormalizer.ConstruirMarcaFolio(folio)} PENDIENTE: aviso a Almacén sin endpoint acordado."));
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        _cache.Remove($"existencias:{medicamento.ClaveInstitucional}");

        return new CambioEstadoLoteResponse(
            folio, medicamento.ClaveInstitucional, lote.NumeroLote, estadoAnterior, estadoNuevo, piezas, reservadas, ubicaciones, false);
    }
}
