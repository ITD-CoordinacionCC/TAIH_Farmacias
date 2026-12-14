using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Devoluciones;

public sealed record PartidaDevolucionItem(
    string ClaveMedicamento,
    string? NumeroLote,
    int CantidadDevuelta,
    bool? EmpaqueIntegro = true,
    string? Condicion = null);

/// <summary>
/// Command para registrar devolución y conciliación de medicación no administrada (FAR-10 / CDU-09).
/// </summary>
public sealed record RegistrarDevolucionCommand(
    string ModuloOrigen,
    string FolioReferencia,
    string? FolioDespachoOrigen,
    string? PacienteUuid,
    string? PersonalUuid,
    string? Motivo,
    IReadOnlyList<PartidaDevolucionItem> Partidas) : ICommand<RegistrarDevolucionResponse>;

public sealed record RegistrarDevolucionResponse(
    string FolioDevolucion,
    string Estado,
    bool EsRepetida);

public sealed class RegistrarDevolucionValidator : AbstractValidator<RegistrarDevolucionCommand>
{
    public RegistrarDevolucionValidator()
    {
        RuleFor(x => x.ModuloOrigen).NotEmpty().Must(ContratoNormalizer.EsModuloValido);
        RuleFor(x => x.FolioReferencia).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Partidas).NotEmpty();

        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
            p.RuleFor(x => x.CantidadDevuelta).GreaterThan(0);
        });
    }
}

public sealed class RegistrarDevolucionHandler
    : IRequestHandler<RegistrarDevolucionCommand, RegistrarDevolucionResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IMemoryCache _cache;

    public RegistrarDevolucionHandler(IWriteDbContext writeDb, IMemoryCache cache)
    {
        _writeDb = writeDb;
        _cache = cache;
    }

    public async Task<RegistrarDevolucionResponse> Handle(
        RegistrarDevolucionCommand request,
        CancellationToken cancellationToken)
    {
        var modulo = ContratoNormalizer.NormalizarModulo(request.ModuloOrigen);
        var refKey = $"{modulo}:{request.FolioReferencia.Trim()}";

        var existente = await _writeDb.Devoluciones
            .Include(d => d.Detalles)
            .FirstOrDefaultAsync(d => d.ReferenciaExterna == refKey, cancellationToken);

        if (existente is not null)
        {
            var folioPrevio = ContratoNormalizer.ExtraerFolioDeObservaciones(existente.Observaciones)
                              ?? $"FAR-DEV-{existente.DevolucionId:D6}";
            var estadoApiPrevio = existente.Detalles.All(x => x.ReincorporarInventario)
                ? "CONCILIADA_REINGRESO"
                : "CONCILIADA_MERMA";

            return new RegistrarDevolucionResponse(folioPrevio, estadoApiPrevio, true);
        }

        var partidasNorm = request.Partidas
            .Select(p => p with { ClaveMedicamento = ContratoNormalizer.NormalizarClave(p.ClaveMedicamento) })
            .ToList();

        var claves = partidasNorm.Select(p => p.ClaveMedicamento).Distinct().ToList();
        var meds = await _writeDb.Medicamentos
            .Where(m => claves.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);

        foreach (var clave in claves)
        {
            if (!meds.ContainsKey(clave))
            {
                throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", $"No existe medicamento activo con clave '{clave}'.");
            }
        }

        var ahora = DateTimeOffset.UtcNow;
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var folioDevolucion = ContratoNormalizer.GenerarFolio("DEV");
        var motivoDb = string.IsNullOrWhiteSpace(request.Motivo)
            ? $"Devolución médica desde {modulo}"
            : request.Motivo.Trim();
        if (motivoDb.Length > 200) motivoDb = motivoDb[..200];

        var todoReingresado = true;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var devolucion = new Devolucion
            {
                ReferenciaExterna = refKey,
                Motivo = motivoDb,
                Estado = EstadoDevolucion.Conciliada,
                RegistradoPor = request.PersonalUuid?.Trim() ?? request.PacienteUuid?.Trim(),
                FechaDevolucion = ahora,
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDevolucion)} Origen:{request.FolioDespachoOrigen ?? "N/A"}"
            };

            _writeDb.Devoluciones.Add(devolucion);
            await _writeDb.SaveChangesAsync(ct);

            var almacenCentralId = await _writeDb.Almacenes
                .OrderBy(a => a.AlmacenId)
                .Select(a => a.AlmacenId)
                .FirstOrDefaultAsync(ct);

            foreach (var partida in partidasNorm)
            {
                var med = meds[partida.ClaveMedicamento];
                var lote = !string.IsNullOrWhiteSpace(partida.NumeroLote)
                    ? await _writeDb.Lotes.FirstOrDefaultAsync(
                        l => l.MedicamentoId == med.MedicamentoId && l.NumeroLote == partida.NumeroLote.Trim(),
                        ct)
                    : null;

                lote ??= await _writeDb.Lotes
                    .Where(l => l.MedicamentoId == med.MedicamentoId)
                    .OrderByDescending(l => l.LoteId)
                    .FirstOrDefaultAsync(ct);

                // Si el medicamento existía sin lotes previos (ej. stock inicial 0) crea lote trazable de devolución
                if (lote is null)
                {
                    lote = new Lote
                    {
                        MedicamentoId = med.MedicamentoId,
                        NumeroLote = string.IsNullOrWhiteSpace(partida.NumeroLote)
                            ? $"LOT-DEV-{DateTime.Now:yyMMdd}"
                            : partida.NumeroLote.Trim(),
                        FechaCaducidad = hoy.AddMonths(12),
                        Estado = EstadoLote.Activo
                    };
                    _writeDb.Lotes.Add(lote);
                    await _writeDb.SaveChangesAsync(ct);
                }

                var caducado = lote.FechaCaducidad < hoy;
                var condSolicitada = partida.Condicion?.Trim().ToUpperInvariant();
                var empaqueIntegro = partida.EmpaqueIntegro != false;

                var reincorporar = empaqueIntegro
                                   && !caducado
                                   && condSolicitada is not (CondicionDevolucion.Danado or CondicionDevolucion.Caducado or CondicionDevolucion.NoApto);

                if (!reincorporar)
                {
                    todoReingresado = false;
                }

                var condicionFinal = reincorporar
                    ? CondicionDevolucion.Integro
                    : caducado
                        ? CondicionDevolucion.Caducado
                        : condSolicitada is CondicionDevolucion.Danado or CondicionDevolucion.NoApto
                            ? condSolicitada
                            : CondicionDevolucion.NoApto;

                _writeDb.DetallesDevolucion.Add(new DetalleDevolucion
                {
                    DevolucionId = devolucion.DevolucionId,
                    LoteId = lote.LoteId,
                    Cantidad = partida.CantidadDevuelta,
                    Condicion = condicionFinal,
                    ReincorporarInventario = reincorporar,
                    Observaciones = reincorporar ? "Apto para reingreso PEPS" : $"Merma ({condicionFinal})"
                });

                if (reincorporar && almacenCentralId > 0)
                {
                    var existencia = await _writeDb.Existencias
                        .FirstOrDefaultAsync(e => e.LoteId == lote.LoteId, ct);

                    if (existencia is null)
                    {
                        existencia = new Existencia
                        {
                            LoteId = lote.LoteId,
                            AlmacenId = almacenCentralId,
                            CantidadExistente = partida.CantidadDevuelta,
                            CantidadReservada = 0,
                            CantidadMinima = 10,
                            UbicacionFisica = "Devoluciones Conciliadas",
                            FechaActualizacion = ahora
                        };
                        _writeDb.Existencias.Add(existencia);
                    }
                    else
                    {
                        existencia.CantidadExistente += partida.CantidadDevuelta;
                        existencia.FechaActualizacion = ahora;
                    }

                    _writeDb.MovimientosInventario.Add(new MovimientoInventario
                    {
                        LoteId = lote.LoteId,
                        AlmacenId = existencia.AlmacenId,
                        TipoMovimiento = TipoMovimientoInventario.Devolucion,
                        Cantidad = partida.CantidadDevuelta,
                        Motivo = motivoDb,
                        Referencia = folioDevolucion,
                        Observaciones = $"Reingreso íntegro desde {modulo}",
                        FechaMovimiento = ahora
                    });
                }
            }

            var registroIntermodular = BitacoraHelper.Crear(
                modulo, "FAR", TipoOperacionBitacora.DevolucionFisicaRecibida, folioDevolucion,
                new
                {
                    folioDevolucion,
                    moduloOrigen = modulo,
                    request.FolioReferencia,
                    request.FolioDespachoOrigen,
                    recibidoPor = request.PersonalUuid,
                    partidas = partidasNorm.Select(p => new { p.ClaveMedicamento, p.CantidadDevuelta, p.NumeroLote })
                },
                observaciones: "Devolución física recibida y conciliada en Farmacia.", acuse: true);
            registroIntermodular.EstadoEnvio = "ENTREGADO";
            registroIntermodular.AcusePor = request.PersonalUuid?.Trim();
            _writeDb.BitacoraIntermodular.Add(registroIntermodular);

            // Outbox durable: el módulo que originó el despacho puede consultar el mensaje y responder con /acuse.
            _writeDb.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                modulo,
                folioDevolucion,
                "ACUSE_DEVOLUCION",
                new
                {
                    folioDevolucion,
                    folioOrigen = request.FolioDespachoOrigen,
                    request.FolioReferencia,
                    request.Motivo,
                    moduloDestino = modulo,
                    recibidoPor = request.PersonalUuid,
                    partidas = partidasNorm.Select(p => new { p.ClaveMedicamento, p.CantidadDevuelta, p.NumeroLote })
                }));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

        var estadoApi = todoReingresado ? "CONCILIADA_REINGRESO" : "CONCILIADA_MERMA";
        return new RegistrarDevolucionResponse(folioDevolucion, estadoApi, false);
    }
}
