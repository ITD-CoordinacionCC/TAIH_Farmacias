using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.Medicamentos.Queries.ListarMedicamentos;

public sealed record MedicamentoCatalogoDto(
    string ClaveMedicamento,
    string NombreGenerico,
    string DenominacionGenerica,
    string Concentracion,
    string Presentacion,
    IReadOnlyList<string> ViasAdministracion,
    string? GrupoTerapeutico,
    bool EsControlado,
    string? FraccionControlado,
    bool RequiereRedFria,
    bool AltoRiesgo,
    bool Activo);

/// <summary>
/// Query de catálogo institucional oficial de medicamentos propiedad de Farmacia (FAR-1) sobre Réplica Read-Only.
/// </summary>
public sealed record ListarMedicamentosQuery(
    string? ClaveMedicamento = null,
    string? Busqueda = null,
    bool? SoloAltoRiesgo = null,
    bool? SoloRedFria = null) : IQuery<IReadOnlyList<MedicamentoCatalogoDto>>;

public sealed class ListarMedicamentosHandler
    : IRequestHandler<ListarMedicamentosQuery, IReadOnlyList<MedicamentoCatalogoDto>>
{
    private readonly IReadDbContext _readDb;

    public ListarMedicamentosHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<MedicamentoCatalogoDto>> Handle(
        ListarMedicamentosQuery request,
        CancellationToken cancellationToken)
    {
        var query = _readDb.Medicamentos.Where(m => m.Activo);

        if (request.SoloAltoRiesgo == true)
        {
            query = query.Where(m => m.AltoRiesgo);
        }

        if (request.SoloRedFria == true)
        {
            query = query.Where(m => m.RequiereRedFria);
        }

        var items = await query
            .OrderBy(m => m.DenominacionGenerica)
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.ClaveMedicamento))
        {
            var claveNorm = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
            items = items.Where(m => m.ClaveInstitucional == claveNorm).ToList();
        }

        if (!string.IsNullOrWhiteSpace(request.Busqueda))
        {
            var term = request.Busqueda.Trim();
            var termClave = ContratoNormalizer.NormalizarClave(term);
            items = items
                .Where(m => m.ClaveInstitucional.Contains(termClave, StringComparison.OrdinalIgnoreCase)
                            || m.DenominacionGenerica.Contains(term, StringComparison.OrdinalIgnoreCase)
                            || (m.GrupoTerapeutico?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
        }

        return items
            .Select(m => new MedicamentoCatalogoDto(
                ClaveMedicamento: m.ClaveInstitucional,
                NombreGenerico: m.DenominacionGenerica,
                DenominacionGenerica: m.DenominacionGenerica,
                Concentracion: m.Concentracion,
                Presentacion: m.Presentacion,
                ViasAdministracion: m.ViasAdministracion,
                GrupoTerapeutico: m.GrupoTerapeutico,
                EsControlado: !string.IsNullOrWhiteSpace(m.FraccionControlada),
                FraccionControlado: FormatearFraccionContrato(m.FraccionControlada),
                RequiereRedFria: m.RequiereRedFria,
                AltoRiesgo: m.AltoRiesgo,
                Activo: m.Activo))
            .ToList();
    }

    private static string? FormatearFraccionContrato(string? fraccionBd) =>
        string.IsNullOrWhiteSpace(fraccionBd)
            ? null
            : fraccionBd.Trim().ToUpperInvariant() switch
            {
                "I" => "FRACCION_I",
                "II" => "FRACCION_II",
                "III" => "FRACCION_III",
                var otra => otra
            };
}
