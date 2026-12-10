using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Vales;

public sealed record ValeDetalleResponse(
    string FolioVale,
    string CodigoBarras,
    string FolioReceta,
    string ClaveMedicamento,
    string DenominacionGenerica,
    int CantidadPendiente,
    string Estado,
    string FechaEmision,
    string FechaVigencia,
    bool Vencido);

/// <summary>
/// Query para consultar un vale por folio o código de barras desde Réplica Read-Only (CDU-05 / CDU-06).
/// </summary>
public sealed record ObtenerValeQuery(string FolioVale) : IQuery<ValeDetalleResponse>;

public sealed class ObtenerValeValidator : AbstractValidator<ObtenerValeQuery>
{
    public ObtenerValeValidator()
    {
        RuleFor(x => x.FolioVale).NotEmpty().MaximumLength(150);
    }
}

public sealed class ObtenerValeHandler : IRequestHandler<ObtenerValeQuery, ValeDetalleResponse>
{
    private readonly IReadDbContext _readDb;

    public ObtenerValeHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<ValeDetalleResponse> Handle(ObtenerValeQuery request, CancellationToken cancellationToken)
    {
        var clave = request.FolioVale.Trim();
        var vale = await _readDb.Vales
            .Include(v => v.DetalleReceta)
            .ThenInclude(d => d!.Receta)
            .FirstOrDefaultAsync(v => v.Folio == clave || v.CodigoBarras == clave, cancellationToken);

        if (vale is null || vale.DetalleReceta is null)
        {
            throw new NotFoundException("VALE_NO_ENCONTRADO", $"No existe un vale con folio o código '{clave}'.");
        }

        var med = await _readDb.Medicamentos
            .FirstOrDefaultAsync(m => m.MedicamentoId == vale.DetalleReceta.MedicamentoId, cancellationToken);

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var vencido = vale.Estado == EstadoVale.Vencido || (vale.Estado == EstadoVale.Pendiente && vale.FechaVigencia < hoy);

        return new ValeDetalleResponse(
            FolioVale: vale.Folio,
            CodigoBarras: vale.CodigoBarras,
            FolioReceta: vale.DetalleReceta.Receta?.Folio ?? string.Empty,
            ClaveMedicamento: med?.ClaveInstitucional ?? string.Empty,
            DenominacionGenerica: med?.DenominacionGenerica ?? string.Empty,
            CantidadPendiente: vale.CantidadPendiente,
            Estado: vencido ? EstadoVale.Vencido : vale.Estado,
            FechaEmision: ContratoNormalizer.FormatearFechaHora(vale.FechaEmision),
            FechaVigencia: vale.FechaVigencia.ToString("yyyy-MM-dd"),
            Vencido: vencido);
    }
}

/// <summary>
/// Command para canjear un vale pendiente contra inventario disponible PEPS (CDU-06).
/// </summary>
public sealed record CanjearValeCommand(
    string FolioVale,
    int? CantidadAEntregar = null,
    string? PersonalUuid = null) : ICommand<CanjearValeResponse>;

public sealed record CanjearValeResponse(
    string FolioVale,
    string EstadoVale,
    string FolioReceta,
    string EstadoReceta,
    int CantidadEntregada,
    int CantidadRestantePendiente,
    string FechaCanje,
    bool EsRepetida);

public sealed class CanjearValeValidator : AbstractValidator<CanjearValeCommand>
{
    public CanjearValeValidator()
    {
        RuleFor(x => x.FolioVale).NotEmpty().MaximumLength(150);
        RuleFor(x => x.CantidadAEntregar)
            .Must(c => !c.HasValue || c.Value > 0)
            .WithMessage("La cantidadAEntregar debe ser mayor a cero.");
    }
}

public sealed class CanjearValeHandler : IRequestHandler<CanjearValeCommand, CanjearValeResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IMemoryCache _cache;

    public CanjearValeHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _cache = cache;
    }

    public async Task<CanjearValeResponse> Handle(CanjearValeCommand request, CancellationToken cancellationToken)
    {
        var clave = request.FolioVale.Trim();
        var vale = await _writeDb.Vales
            .Include(v => v.Canjes)
            .Include(v => v.DetalleReceta)
            .ThenInclude(d => d!.Receta)
            .ThenInclude(r => r!.Detalles)
            .ThenInclude(d => d.Vales)
            .FirstOrDefaultAsync(v => v.Folio == clave || v.CodigoBarras == clave, cancellationToken);

        if (vale is null || vale.DetalleReceta?.Receta is null)
        {
            throw new NotFoundException("VALE_NO_ENCONTRADO", $"No existe un vale con folio o código '{clave}'.");
        }

        var receta = vale.DetalleReceta.Receta;

        if (vale.Estado == EstadoVale.Canjeado)
        {
            var ultimoCanje = vale.Canjes.OrderByDescending(c => c.CanjeId).FirstOrDefault();
            return new CanjearValeResponse(
                FolioVale: vale.Folio,
                EstadoVale: vale.Estado,
                FolioReceta: receta.Folio,
                EstadoReceta: receta.Estado,
                CantidadEntregada: ultimoCanje?.CantidadEntregada ?? vale.CantidadPendiente,
                CantidadRestantePendiente: 0,
                FechaCanje: ContratoNormalizer.FormatearFechaHora(ultimoCanje?.FechaCanje ?? DateTimeOffset.UtcNow),
                EsRepetida: true);
        }

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        if (vale.FechaVigencia < hoy)
        {
            vale.Estado = EstadoVale.Vencido;
            await _writeDb.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleException("VALE_VENCIDO", $"El vale '{vale.Folio}' venció el {vale.FechaVigencia:yyyy-MM-dd}.");
        }

        if (vale.Estado != EstadoVale.Pendiente)
        {
            throw new BusinessRuleException("VALE_NO_CANJEABLE", $"El vale '{vale.Folio}' está en estado '{vale.Estado}'.");
        }

        var objetivo = request.CantidadAEntregar ?? vale.CantidadPendiente;
        if (objetivo > vale.CantidadPendiente)
        {
            throw new BusinessRuleException(
                "CANTIDAD_EXCEDE_VALE",
                $"La cantidad solicitada ({objetivo}) excede el saldo del vale ({vale.CantidadPendiente}).",
                400);
        }

        var med = await _writeDb.Medicamentos
            .FirstOrDefaultAsync(m => m.MedicamentoId == vale.DetalleReceta.MedicamentoId, cancellationToken);

        var ahora = DateTimeOffset.UtcNow;
        var peps = await InventarioPepsHelper.AsignarAsync(
            _writeDb,
            vale.DetalleReceta.MedicamentoId,
            objetivo,
            soloReservar: false,
            tipoMovimiento: TipoMovimientoInventario.Salida,
            referenciaFolio: vale.Folio,
            motivoMovimiento: $"Canje de vale por desabasto (CDU-06) - {receta.Folio}",
            usuarioReferencia: request.PersonalUuid,
            ahora: ahora,
            cancellationToken: cancellationToken);

        var totalEntregado = peps.Asignaciones.Sum(a => a.CantidadAsignada);
        if (totalEntregado == 0)
        {
            if (med is not null)
            {
                await _almacenClient.SolicitarResurtidoAsync(
                    med.ClaveInstitucional,
                    Math.Max(vale.CantidadPendiente * 2, 50),
                    vale.Folio,
                    PrioridadUrgente.Alta,
                    cancellationToken);
            }

            throw new BusinessRuleException(
                "STOCK_INSUFICIENTE",
                $"Aún no existen existencias disponibles para canjear el vale '{vale.Folio}'. Se reiteró resurtido a Almacén.");
        }

        var restanteVale = vale.CantidadPendiente - totalEntregado;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var dispensacion = new DispensacionRegistro
            {
                RecetaId = receta.RecetaId,
                Estado = EstadoDispensacion.Entregada,
                AuxiliarReferencia = request.PersonalUuid?.Trim(),
                FechaAlistamiento = ahora,
                FechaEntrega = ahora,
                Observaciones = $"Canje de vale {vale.Folio}",
                FechaRegistro = ahora
            };

            _writeDb.Dispensaciones.Add(dispensacion);
            await _writeDb.SaveChangesAsync(ct);

            foreach (var item in peps.Asignaciones)
            {
                _writeDb.DetallesDispensacion.Add(new DetalleDispensacion
                {
                    DispensacionId = dispensacion.DispensacionId,
                    DetalleRecetaId = vale.DetalleRecetaId,
                    LoteId = item.Existencia.LoteId,
                    AlmacenId = item.Existencia.AlmacenId,
                    Cantidad = item.CantidadAsignada,
                    FechaRegistro = ahora
                });
            }

            _writeDb.CanjesVales.Add(new CanjeVale
            {
                ValeId = vale.ValeId,
                DispensacionId = dispensacion.DispensacionId,
                CantidadEntregada = totalEntregado,
                PersonalReferencia = request.PersonalUuid?.Trim(),
                FechaCanje = ahora
            });

            vale.DetalleReceta.CantidadDispensada += totalEntregado;

            // Hospitalin.sql tiene CHECK (cantidad_pendiente > 0): al completar canje se marca CANJEADO preservando > 0.
            if (restanteVale <= 0)
            {
                vale.Estado = EstadoVale.Canjeado;
            }
            else
            {
                vale.CantidadPendiente = restanteVale;
            }

            var quedanValesPendientes = receta.Detalles
                .SelectMany(d => d.Vales)
                .Any(v => v.ValeId != vale.ValeId && v.Estado == EstadoVale.Pendiente);

            if (!quedanValesPendientes && restanteVale <= 0 && (!receta.EsResurtible || receta.NumeroResurtidos >= receta.MaximoResurtidos))
            {
                receta.Estado = EstadoReceta.Entregada;
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        if (med is not null)
        {
            _cache.Remove($"existencias:{med.ClaveInstitucional}");
        }

        return new CanjearValeResponse(
            FolioVale: vale.Folio,
            EstadoVale: vale.Estado,
            FolioReceta: receta.Folio,
            EstadoReceta: receta.Estado,
            CantidadEntregada: totalEntregado,
            CantidadRestantePendiente: Math.Max(0, restanteVale),
            FechaCanje: ContratoNormalizer.FormatearFechaHora(ahora),
            EsRepetida: false);
    }
}
