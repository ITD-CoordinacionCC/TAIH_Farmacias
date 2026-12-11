using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using Farmacia.Dispensacion.Application.Features.Requerimientos;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.CasosAsignados;

public sealed record ValeDisponibleDto(string FolioVale, int CantidadPendiente);
public sealed record SeguimientoResurtidoDto(
    string FolioRequerimiento,
    string? FolioAlmacen,
    string EstadoAlmacen,
    IReadOnlyList<string> FoliosSalida,
    bool RecepcionFisicaConfirmada,
    int CantidadDisponible,
    IReadOnlyList<ValeDisponibleDto> ValesPendientes,
    bool ConsultaSimulada);

public sealed record ConsultarSeguimientoResurtidoQuery(string FolioRequerimiento)
    : IQuery<SeguimientoResurtidoDto>;

public sealed class ConsultarSeguimientoResurtidoValidator : AbstractValidator<ConsultarSeguimientoResurtidoQuery>
{
    public ConsultarSeguimientoResurtidoValidator() => RuleFor(x => x.FolioRequerimiento).NotEmpty().MaximumLength(80);
}

public sealed class ConsultarSeguimientoResurtidoHandler
    : IRequestHandler<ConsultarSeguimientoResurtidoQuery, SeguimientoResurtidoDto>
{
    private readonly IWriteDbContext _db;
    private readonly IAlmacenClient _almacen;
    public ConsultarSeguimientoResurtidoHandler(IWriteDbContext db, IAlmacenClient almacen)
    {
        _db = db;
        _almacen = almacen;
    }

    public async Task<SeguimientoResurtidoDto> Handle(ConsultarSeguimientoResurtidoQuery request, CancellationToken cancellationToken)
    {
        var registro = await RequerimientoLookup.ObtenerAsync(_db, request.FolioRequerimiento, cancellationToken);
        var requerimiento = RequerimientosHelper.Leer(registro);
        if (registro.ModuloDestino != "ALM" || requerimiento.ClaveMedicamento is null)
            throw new BusinessRuleException("REQUERIMIENTO_NO_ES_RESURTIDO", "El folio no corresponde a una solicitud de medicamento a Almacén.");
        if (string.IsNullOrWhiteSpace(requerimiento.FolioExterno))
            throw new BusinessRuleException("REQUERIMIENTO_NO_ENVIADO", "Primero envíe el requerimiento a Almacén para consultar su seguimiento.");

        var resultado = await _almacen.ConsultarSeguimientoAsync(requerimiento.FolioExterno, cancellationToken);
        var estadoAlmacen = resultado.ModuloDisponible && resultado.Encontrada
            ? NormalizarEstadoAlmacen(resultado.Estado)
            : resultado.ModuloDisponible ? "NO_ENCONTRADA" : "PENDIENTE_CONSULTA";

        if (estadoAlmacen is "ENVIADA" or "AUTORIZADA" or "EN_TRANSITO")
        {
            var detalleActual = RequerimientosHelper.Leer(registro);
            if (detalleActual.Estado == EstadoRequerimiento.Enviado)
            {
                RequerimientosHelper.CambiarEstado(registro, detalleActual, EstadoRequerimiento.EnProceso,
                    "SISTEMA", $"Almacén reportó el estado {estadoAlmacen}.");
                await _db.SaveChangesAsync(cancellationToken);
            }
        }

        var medicamento = await _db.Medicamentos.FirstOrDefaultAsync(
            m => m.ClaveInstitucional == requerimiento.ClaveMedicamento, cancellationToken);
        var vales = medicamento is null
            ? []
            : await (from v in _db.Vales
                     join d in _db.DetallesReceta on v.DetalleRecetaId equals d.DetalleRecetaId
                     where d.MedicamentoId == medicamento.MedicamentoId && v.Estado == EstadoVale.Pendiente
                           && v.FechaVigencia >= DateOnly.FromDateTime(DateTime.Today)
                     orderby v.FechaEmision
                     select new ValeDisponibleDto(v.Folio, v.CantidadPendiente)).ToListAsync(cancellationToken);
        var cantidadDisponible = medicamento is null ? 0 : await ObtenerDisponibleAsync(_db, medicamento.MedicamentoId, cancellationToken);
        var recibida = requerimiento.Estado == EstadoRequerimiento.Atendido
                       && await _db.BitacoraIntermodular.AnyAsync(
                           b => b.TipoOperacion == TipoOperacionBitacora.ValesDisponiblesCanje
                                && b.ReferenciaId == requerimiento.FolioRequerimiento, cancellationToken);
        return new SeguimientoResurtidoDto(
            requerimiento.FolioRequerimiento,
            requerimiento.FolioExterno,
            estadoAlmacen,
            resultado.FoliosSalida,
            recibida,
            cantidadDisponible,
            vales,
            !resultado.ModuloDisponible);
    }

    internal static async Task<int> ObtenerDisponibleAsync(IWriteDbContext db, long medicamentoId, CancellationToken ct)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var stock = await (from e in db.Existencias
                           join l in db.Lotes on e.LoteId equals l.LoteId
                           where l.MedicamentoId == medicamentoId && l.Estado == EstadoLote.Activo && l.FechaCaducidad >= hoy
                           select new { e.CantidadExistente, e.CantidadReservada }).ToListAsync(ct);
        return stock.Sum(x => Math.Max(0, x.CantidadExistente - x.CantidadReservada));
    }

    private static string NormalizarEstadoAlmacen(string? estado) => estado?.Trim().ToUpperInvariant() switch
    {
        "ENVIADA" or "ENVIADO" or "RECIBIDA" => "ENVIADA",
        "AUTORIZADA" or "AUTORIZADO" => "AUTORIZADA",
        "EN_TRANSITO" or "EN TRÁNSITO" or "EN TRANSITO" => "EN_TRANSITO",
        "SURTIDA" or "ATENDIDA" or "COMPLETADA" => "SURTIDA",
        "RECHAZADA" or "CANCELADA" => "RECHAZADA",
        null or "" => "ESTADO_DESCONOCIDO",
        var otro => otro
    };

    /// <summary>
    /// CDU-24: confirma disponibilidad local después de que CDU-26 acepta físicamente el lote.
    /// Esta rutina registra el evento para consulta; no envía avisos push.
    /// </summary>
    public static async Task AplicarRecepcionFisicaAsync(
        IWriteDbContext db, string folioSolicitudAlmacen, string folioRecepcion, string? personalUuid, CancellationToken ct)
    {
        var candidatos = await db.BitacoraIntermodular
            .Where(b => b.ModuloOrigen == "FAR" && b.ModuloDestino == "ALM"
                        && RequerimientosHelper.TiposOperacion.Contains(b.TipoOperacion))
            .ToListAsync(ct);
        foreach (var registro in candidatos)
        {
            var detalle = RequerimientosHelper.Leer(registro);
            if (!string.Equals(detalle.FolioExterno, folioSolicitudAlmacen, StringComparison.OrdinalIgnoreCase)
                || detalle.Estado == EstadoRequerimiento.Atendido)
                continue;
            if (!EstadoRequerimiento.PuedeCambiar(detalle.Estado, EstadoRequerimiento.Atendido))
                continue;

            var actualizado = RequerimientosHelper.CambiarEstado(
                registro, detalle, EstadoRequerimiento.Atendido, personalUuid,
                $"Recepción física {folioRecepcion} confirmada por CDU-26.");
            registro.AcusePor = personalUuid?.Trim() ?? "RECEPCION_TECNICA";
            var medicamento = actualizado.ClaveMedicamento is null ? null : await db.Medicamentos.FirstOrDefaultAsync(
                m => m.ClaveInstitucional == actualizado.ClaveMedicamento, ct);
            var vales = medicamento is null
                ? []
                : await (from v in db.Vales
                         join d in db.DetallesReceta on v.DetalleRecetaId equals d.DetalleRecetaId
                         where d.MedicamentoId == medicamento.MedicamentoId && v.Estado == EstadoVale.Pendiente
                               && v.FechaVigencia >= DateOnly.FromDateTime(DateTime.Today)
                         select v.Folio).ToListAsync(ct);
            db.BitacoraIntermodular.Add(BitacoraHelper.Crear("FAR", "CE", TipoOperacionBitacora.ValesDisponiblesCanje,
                actualizado.FolioRequerimiento,
                new { folioSolicitudAlmacen, folioRecepcion, claveMedicamento = actualizado.ClaveMedicamento, valesPendientes = vales },
                "Disponible para consulta por la ventanilla de canje."));
        }
    }
}
