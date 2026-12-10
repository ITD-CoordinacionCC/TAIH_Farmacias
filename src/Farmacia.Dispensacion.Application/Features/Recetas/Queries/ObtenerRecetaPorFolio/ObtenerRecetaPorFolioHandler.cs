using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.Recetas.Queries.ObtenerRecetaPorFolio;

public sealed record ValeResumenDto(
    string FolioVale,
    string ClaveMedicamento,
    int CantidadPendiente,
    string Estado,
    string FechaVigencia);

public sealed record ObtenerRecetaPorFolioResponse(
    string FolioReceta,
    string ModuloOrigen,
    string? FolioReferencia,
    string PacienteUuid,
    string Estado,
    int EntregasAutorizadas,
    int EntregasRealizadas,
    int SaldoPiezasRestante,
    IReadOnlyList<ValeResumenDto> Vales,
    string FechaActualizacion);

/// <summary>
/// Query para consultar el estado de una receta y sus vales desde la Réplica Read-Only (FAR-4).
/// </summary>
public sealed record ObtenerRecetaPorFolioQuery(string FolioReceta) : IQuery<ObtenerRecetaPorFolioResponse>;

public sealed class ObtenerRecetaPorFolioValidator : AbstractValidator<ObtenerRecetaPorFolioQuery>
{
    public ObtenerRecetaPorFolioValidator()
    {
        RuleFor(x => x.FolioReceta)
            .NotEmpty().WithMessage("El folioReceta es obligatorio.")
            .MaximumLength(80);
    }
}

public sealed class ObtenerRecetaPorFolioHandler : IRequestHandler<ObtenerRecetaPorFolioQuery, ObtenerRecetaPorFolioResponse>
{
    private readonly IReadDbContext _readDb;

    public ObtenerRecetaPorFolioHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<ObtenerRecetaPorFolioResponse> Handle(
        ObtenerRecetaPorFolioQuery request,
        CancellationToken cancellationToken)
    {
        var receta = await _readDb.Recetas
            .Include(r => r.Detalles)
            .ThenInclude(d => d.Vales)
            .FirstOrDefaultAsync(r => r.Folio == request.FolioReceta.Trim(), cancellationToken);

        if (receta is null)
        {
            throw new NotFoundException(
                "RECETA_NO_ENCONTRADA",
                $"No existe una receta con el folio '{request.FolioReceta}'.");
        }

        var medicamentoIds = receta.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var clavesPorId = await _readDb.Medicamentos
            .Where(m => medicamentoIds.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, m => m.ClaveInstitucional, cancellationToken);

        var vales = receta.Detalles
            .SelectMany(d => d.Vales.Select(v => new ValeResumenDto(
                FolioVale: v.Folio,
                ClaveMedicamento: clavesPorId.GetValueOrDefault(d.MedicamentoId, string.Empty),
                CantidadPendiente: v.CantidadPendiente,
                Estado: v.Estado,
                FechaVigencia: v.FechaVigencia.ToString("yyyy-MM-dd"))))
            .ToList();

        var totalPrescrito = receta.Detalles.Sum(d => d.CantidadPrescrita);
        var totalDispensado = receta.Detalles.Sum(d => d.CantidadDispensada);
        var entregasRestantes = Math.Max(0, receta.MaximoResurtidos - receta.NumeroResurtidos);
        var saldoRestante = receta.EsResurtible
            ? Math.Max(0, (totalPrescrito - totalDispensado) + (totalPrescrito * entregasRestantes))
            : Math.Max(0, totalPrescrito - totalDispensado);

        var (moduloOrigen, folioRef) = ExtraerReferencia(receta.Observaciones, receta.Origen);

        return new ObtenerRecetaPorFolioResponse(
            FolioReceta: receta.Folio,
            ModuloOrigen: moduloOrigen,
            FolioReferencia: folioRef,
            PacienteUuid: receta.PacienteReferencia,
            Estado: receta.Estado,
            EntregasAutorizadas: receta.MaximoResurtidos,
            EntregasRealizadas: receta.NumeroResurtidos,
            SaldoPiezasRestante: saldoRestante,
            Vales: vales,
            FechaActualizacion: receta.FechaRegistro.ToLocalTime().ToString("yyyy-MM-ddTHH:mm:ss"));
    }

    private static (string ModuloOrigen, string? FolioReferencia) ExtraerReferencia(string? observaciones, string origen)
    {
        if (!string.IsNullOrWhiteSpace(observaciones) && observaciones.StartsWith("[REF:", StringComparison.Ordinal))
        {
            var fin = observaciones.IndexOf(']');
            if (fin > 5)
            {
                var partes = observaciones[5..fin].Split(':', 2);
                if (partes.Length == 2)
                {
                    return (partes[0], partes[1]);
                }
            }
        }

        var codigoFallback = origen switch
        {
            "CONSULTA_EXTERNA" => "CE",
            "URGENCIAS" => "URG",
            "HOSPITALIZACION" => "HOS",
            _ => "FAR"
        };
        return (codigoFallback, null);
    }
}
