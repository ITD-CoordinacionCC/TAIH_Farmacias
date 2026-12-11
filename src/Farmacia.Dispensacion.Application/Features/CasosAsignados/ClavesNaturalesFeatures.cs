using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.CasosAsignados;

// El contrato del hospital pide no mandar IDs de la base de datos. Estas consultas dejan que la auditoría física y los
// traspasos reciban el nombre del almacén y la clave + número de lote, y los convierten al identificador interno.

/// <summary>Busca un almacén activo por su nombre (sin distinguir mayúsculas).</summary>
public sealed record ResolverAlmacenQuery(string Nombre) : IQuery<long>;

public sealed class ResolverAlmacenValidator : AbstractValidator<ResolverAlmacenQuery>
{
    public ResolverAlmacenValidator() => RuleFor(x => x.Nombre).NotEmpty().MaximumLength(150);
}

public sealed class ResolverAlmacenHandler(IReadDbContext readDb) : IRequestHandler<ResolverAlmacenQuery, long>
{
    public async Task<long> Handle(ResolverAlmacenQuery request, CancellationToken cancellationToken)
    {
        var nombre = request.Nombre.Trim().ToUpper();
        var almacen = await readDb.Almacenes.FirstOrDefaultAsync(a => a.Activo && a.Nombre.ToUpper() == nombre, cancellationToken)
            ?? throw new NotFoundException("ALMACEN_NO_ENCONTRADO", $"No existe un almacén activo llamado '{request.Nombre.Trim()}'.");
        return almacen.AlmacenId;
    }
}

/// <summary>Busca un lote por la clave institucional del medicamento y el número de lote.</summary>
public sealed record ResolverLoteQuery(string ClaveMedicamento, string NumeroLote) : IQuery<long>;

public sealed class ResolverLoteValidator : AbstractValidator<ResolverLoteQuery>
{
    public ResolverLoteValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
    }
}

public sealed class ResolverLoteHandler(IReadDbContext readDb) : IRequestHandler<ResolverLoteQuery, long>
{
    public async Task<long> Handle(ResolverLoteQuery request, CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
        var numero = request.NumeroLote.Trim();
        var lote = await readDb.Lotes
            .Where(l => l.NumeroLote == numero && l.Medicamento!.ClaveInstitucional == clave)
            .Select(l => (long?)l.LoteId)
            .FirstOrDefaultAsync(cancellationToken);
        return lote ?? throw new NotFoundException("LOTE_NO_ENCONTRADO", $"No existe el lote '{numero}' del medicamento '{clave}'.");
    }
}

/// <summary>CDU-28: catálogo con el identificador interno, para que Farmacia pueda editar sus propios registros.</summary>
public sealed record ListarMedicamentosAdministracionQuery(string? Busqueda) : IQuery<IReadOnlyList<MedicamentoAdministracionDto>>;

public sealed class ListarMedicamentosAdministracionHandler(IReadDbContext readDb)
    : IRequestHandler<ListarMedicamentosAdministracionQuery, IReadOnlyList<MedicamentoAdministracionDto>>
{
    public async Task<IReadOnlyList<MedicamentoAdministracionDto>> Handle(ListarMedicamentosAdministracionQuery request, CancellationToken cancellationToken)
    {
        var query = readDb.Medicamentos;
        if (!string.IsNullOrWhiteSpace(request.Busqueda))
        {
            var texto = request.Busqueda.Trim().ToUpper();
            query = query.Where(m => m.ClaveInstitucional.Contains(texto) || m.DenominacionGenerica.ToUpper().Contains(texto));
        }

        var medicamentos = await query.OrderBy(m => m.DenominacionGenerica).ToListAsync(cancellationToken);
        return medicamentos.Select(m => new MedicamentoAdministracionDto(
            m.MedicamentoId, m.ClaveInstitucional, m.DenominacionGenerica, m.Concentracion, m.Presentacion, m.ViasAdministracion,
            m.GrupoTerapeutico, m.FraccionControlada, m.RequiereRedFria, m.AltoRiesgo, m.Activo, Creado: false)).ToList();
    }
}

/// <summary>CDU-25: equivalencias configuradas (activas e inactivas) con su identificador, para poder editarlas.</summary>
public sealed record ListarAlternativasCatalogoQuery(string? ClaveOrigen) : IQuery<IReadOnlyList<AlternativaCatalogoDto>>;

public sealed class ListarAlternativasCatalogoHandler(IReadDbContext readDb)
    : IRequestHandler<ListarAlternativasCatalogoQuery, IReadOnlyList<AlternativaCatalogoDto>>
{
    public async Task<IReadOnlyList<AlternativaCatalogoDto>> Handle(ListarAlternativasCatalogoQuery request, CancellationToken cancellationToken)
    {
        var claves = await readDb.Medicamentos.ToDictionaryAsync(m => m.MedicamentoId, m => m.ClaveInstitucional, cancellationToken);
        var alternativas = await readDb.AlternativasTerapeuticas.OrderBy(a => a.AlternativaId).ToListAsync(cancellationToken);

        var origen = string.IsNullOrWhiteSpace(request.ClaveOrigen) ? null : ContratoNormalizer.NormalizarClave(request.ClaveOrigen);
        return alternativas
            .Select(a => new AlternativaCatalogoDto(a.AlternativaId,
                claves.GetValueOrDefault(a.MedicamentoOrigenId, string.Empty),
                claves.GetValueOrDefault(a.MedicamentoAlternativoId, string.Empty),
                a.Justificacion, a.RequiereAutorizacionMedica, a.Activa))
            .Where(a => origen is null || a.ClaveOrigen == origen)
            .ToList();
    }
}
