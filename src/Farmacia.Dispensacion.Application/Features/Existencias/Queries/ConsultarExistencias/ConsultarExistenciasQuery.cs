using Farmacia.Dispensacion.Application.Common.Interfaces;

namespace Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;

/// <summary>
/// Query para consultar disponibilidad de medicamento y alternativas desde Réplica Read-Only (FAR-2 / CDU-16).
/// </summary>
public sealed record ConsultarExistenciasQuery(string ClaveMedicamento) : IQuery<ConsultarExistenciasResponse>;

public sealed record AlternativaStockDto(
    string ClaveMedicamento,
    string NombreGenerico,
    int CantidadDisponible);

public sealed record ConsultarExistenciasResponse(
    string ClaveMedicamento,
    bool Disponible,
    int CantidadDisponible,
    IReadOnlyList<AlternativaStockDto> Alternativas);
