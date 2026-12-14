using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Common.Services;

public sealed record AsignacionLotePeps(Existencia Existencia, Lote Lote, int CantidadAsignada);

public sealed record ResultadoPeps(
    IReadOnlyList<AsignacionLotePeps> Asignaciones,
    int CantidadFaltante);

/// <summary>
/// Motor compartido de asignación, descuento y reingreso PEPS/FEFO sobre IWriteDbContext (BD Primaria).
/// </summary>
public static class InventarioPepsHelper
{
    public static async Task<ResultadoPeps> AsignarAsync(
        IWriteDbContext writeDb,
        long medicamentoId,
        int cantidadSolicitada,
        bool soloReservar,
        string? tipoMovimiento,
        string referenciaFolio,
        string motivoMovimiento,
        string? usuarioReferencia,
        DateTimeOffset ahora,
        string? subalmacenPreferido = null,
        CancellationToken cancellationToken = default)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var existencias = await writeDb.Existencias
            .Include(e => e.Lote)
            .Include(e => e.Almacen)
            .Where(e => e.Lote != null
                        && e.Lote.MedicamentoId == medicamentoId
                        && e.Lote.Estado == EstadoLote.Activo
                        && e.Lote.FechaCaducidad >= hoy
                        && (e.CantidadExistente - e.CantidadReservada) > 0)
            .OrderBy(e => e.Lote!.FechaCaducidad)
            .ThenBy(e => e.ExistenciaId)
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(subalmacenPreferido))
        {
            existencias = existencias
                .OrderByDescending(e => e.Almacen != null &&
                                        e.Almacen.Nombre.Contains(subalmacenPreferido, StringComparison.OrdinalIgnoreCase))
                .ThenBy(e => e.Lote!.FechaCaducidad)
                .ThenBy(e => e.ExistenciaId)
                .ToList();
        }

        var asignaciones = new List<AsignacionLotePeps>();
        var restante = cantidadSolicitada;

        foreach (var existencia in existencias)
        {
            if (restante <= 0)
            {
                break;
            }

            var disponible = existencia.CantidadDisponible;
            if (disponible <= 0 || existencia.Lote is null)
            {
                continue;
            }

            var asignar = Math.Min(disponible, restante);

            if (soloReservar)
            {
                existencia.CantidadReservada += asignar;
            }
            else
            {
                existencia.CantidadExistente -= asignar;

                writeDb.MovimientosInventario.Add(new MovimientoInventario
                {
                    LoteId = existencia.LoteId,
                    AlmacenId = existencia.AlmacenId,
                    TipoMovimiento = tipoMovimiento ?? TipoMovimientoInventario.Salida,
                    Cantidad = asignar,
                    Motivo = Truncar(motivoMovimiento, 200),
                    Referencia = Truncar(referenciaFolio, 100),
                    Observaciones = usuarioReferencia is null ? null : $"Usuario:{usuarioReferencia}",
                    FechaMovimiento = ahora
                });
            }

            existencia.FechaActualizacion = ahora;
            restante -= asignar;
            asignaciones.Add(new AsignacionLotePeps(existencia, existencia.Lote, asignar));
        }

        return new ResultadoPeps(asignaciones, restante);
    }

    public static async Task ConfirmarSalidaDeReservaAsync(
        IWriteDbContext writeDb,
        long loteId,
        long almacenId,
        int cantidad,
        string referenciaFolio,
        string motivo,
        string? usuarioReferencia,
        DateTimeOffset ahora,
        CancellationToken cancellationToken = default)
    {
        var existencia = await writeDb.Existencias
            .FirstOrDefaultAsync(e => e.LoteId == loteId && e.AlmacenId == almacenId, cancellationToken);

        if (existencia is null)
        {
            return;
        }

        // Un lote bloqueado o retirado después de reservarse ya no puede salir del inventario.
        var lote = await writeDb.Lotes
            .Where(l => l.LoteId == loteId)
            .Select(l => new { l.NumeroLote, l.Estado })
            .FirstOrDefaultAsync(cancellationToken);

        if (lote is not null && lote.Estado is EstadoLote.Bloqueado or EstadoLote.Retirado)
        {
            throw new BusinessRuleException(
                "LOTE_BLOQUEADO",
                $"El lote '{lote.NumeroLote}' está {lote.Estado} por alerta sanitaria y no se puede dispensar.");
        }

        var descontar = Math.Min(cantidad, existencia.CantidadExistente);
        existencia.CantidadExistente = Math.Max(0, existencia.CantidadExistente - descontar);
        existencia.CantidadReservada = Math.Max(0, existencia.CantidadReservada - Math.Min(descontar, existencia.CantidadReservada));
        existencia.FechaActualizacion = ahora;

        if (descontar > 0)
        {
            writeDb.MovimientosInventario.Add(new MovimientoInventario
            {
                LoteId = loteId,
                AlmacenId = almacenId,
                TipoMovimiento = TipoMovimientoInventario.Salida,
                Cantidad = descontar,
                Motivo = Truncar(motivo, 200),
                Referencia = Truncar(referenciaFolio, 100),
                Observaciones = usuarioReferencia is null ? null : $"Usuario:{usuarioReferencia}",
                FechaMovimiento = ahora
            });
        }
    }

    public static async Task LiberarReservaAsync(
        IWriteDbContext writeDb,
        long loteId,
        long almacenId,
        int cantidad,
        DateTimeOffset ahora,
        CancellationToken cancellationToken = default)
    {
        var existencia = await writeDb.Existencias
            .FirstOrDefaultAsync(e => e.LoteId == loteId && e.AlmacenId == almacenId, cancellationToken);
        if (existencia is null)
            throw new BusinessRuleException("EXISTENCIA_NO_ENCONTRADA", "No se encontró la existencia de la reserva que se desea liberar.");
        if (existencia.CantidadReservada < cantidad)
            throw new BusinessRuleException("RESERVA_INCONSISTENTE", "La reserva registrada es menor que la cantidad a liberar.");
        existencia.CantidadReservada -= cantidad;
        existencia.FechaActualizacion = ahora;
    }

    public static string ConstruirSubalmacenPorModulo(string moduloNormalizado) =>
        moduloNormalizado switch
        {
            "URG" => "Urgencias",
            "QX" => "Quirófano",
            _ => "Central"
        };

    private static string Truncar(string texto, int max) =>
        texto.Length <= max ? texto : texto[..max];
}
