using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;

public sealed class ConsultarExistenciasHandler : IRequestHandler<ConsultarExistenciasQuery, ConsultarExistenciasResponse>
{
    private readonly IReadDbContext _readDb;
    private readonly IMemoryCache _cache;

    public ConsultarExistenciasHandler(IReadDbContext readDb, IMemoryCache cache)
    {
        _readDb = readDb;
        _cache = cache;
    }

    public async Task<ConsultarExistenciasResponse> Handle(
        ConsultarExistenciasQuery request,
        CancellationToken cancellationToken)
    {
        var claveNormalizada = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
        var cacheKey = $"existencias:{claveNormalizada}";
        if (_cache.TryGetValue<ConsultarExistenciasResponse>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        var medicamento = await _readDb.Medicamentos
            .FirstOrDefaultAsync(m => m.ClaveInstitucional == claveNormalizada && m.Activo, cancellationToken);

        if (medicamento is null)
        {
            throw new NotFoundException(
                "MEDICAMENTO_NO_ENCONTRADO",
                $"No existe un medicamento activo con clave '{claveNormalizada}'.");
        }

        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var existenciasActivas = await _readDb.Existencias
            .Join(
                _readDb.Lotes,
                e => e.LoteId,
                l => l.LoteId,
                (e, l) => new { Existencia = e, Lote = l })
            .Where(x => x.Lote.MedicamentoId == medicamento.MedicamentoId
                        && x.Lote.Estado == EstadoLote.Activo
                        && x.Lote.FechaCaducidad >= hoy)
            .Select(x => new { x.Existencia.CantidadExistente, x.Existencia.CantidadReservada })
            .ToListAsync(cancellationToken);

        var cantidadDisponible = existenciasActivas.Sum(x => Math.Max(0, x.CantidadExistente - x.CantidadReservada));

        var response = new ConsultarExistenciasResponse(
            ClaveMedicamento: medicamento.ClaveInstitucional,
            Disponible: cantidadDisponible > 0,
            CantidadDisponible: cantidadDisponible,
            Alternativas: await ConsultarAlternativasAsync(medicamento.MedicamentoId, hoy, cancellationToken));

        _cache.Set(cacheKey, response, TimeSpan.FromSeconds(15));
        return response;
    }

    /// <summary>
    /// Equivalencias activas del catálogo de alternativas terapéuticas que tienen existencia disponible
    /// (misma regla que la consulta de alternativas de CDU-25).
    /// </summary>
    private async Task<IReadOnlyList<AlternativaStockDto>> ConsultarAlternativasAsync(
        long medicamentoOrigenId, DateOnly hoy, CancellationToken cancellationToken)
    {
        var equivalentes = await (from a in _readDb.AlternativasTerapeuticas
                                  join m in _readDb.Medicamentos on a.MedicamentoAlternativoId equals m.MedicamentoId
                                  where a.MedicamentoOrigenId == medicamentoOrigenId && a.Activa && m.Activo
                                  select new { m.MedicamentoId, m.ClaveInstitucional, m.DenominacionGenerica })
            .ToListAsync(cancellationToken);
        if (equivalentes.Count == 0)
        {
            return [];
        }

        var ids = equivalentes.Select(e => e.MedicamentoId).ToList();
        var existencias = await (from e in _readDb.Existencias
                                 join l in _readDb.Lotes on e.LoteId equals l.LoteId
                                 where ids.Contains(l.MedicamentoId) && l.Estado == EstadoLote.Activo && l.FechaCaducidad >= hoy
                                 select new { l.MedicamentoId, e.CantidadExistente, e.CantidadReservada })
            .ToListAsync(cancellationToken);

        return equivalentes
            .Select(e => new AlternativaStockDto(
                e.ClaveInstitucional,
                e.DenominacionGenerica,
                existencias.Where(x => x.MedicamentoId == e.MedicamentoId)
                    .Sum(x => Math.Max(0, x.CantidadExistente - x.CantidadReservada))))
            .Where(a => a.CantidadDisponible > 0)
            .OrderBy(a => a.NombreGenerico)
            .ToList();
    }
}
