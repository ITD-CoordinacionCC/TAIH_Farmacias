using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.CasosAsignados;

public sealed record ConfigurarMedicamentoCommand(
    long? Id,
    string ClaveInstitucional,
    string DenominacionGenerica,
    string Concentracion,
    string Presentacion,
    IReadOnlyList<string> ViasAdministracion,
    string? GrupoTerapeutico,
    string? FraccionControlada,
    bool RequiereRedFria,
    bool AltoRiesgo,
    bool Activo = true) : ICommand<MedicamentoAdministracionDto>;

public sealed record MedicamentoAdministracionDto(
    long Id, string ClaveInstitucional, string DenominacionGenerica, string Concentracion,
    string Presentacion, IReadOnlyList<string> ViasAdministracion, string? GrupoTerapeutico,
    string? FraccionControlada, bool RequiereRedFria, bool AltoRiesgo, bool Activo, bool Creado);

public sealed class ConfigurarMedicamentoValidator : AbstractValidator<ConfigurarMedicamentoCommand>
{
    public ConfigurarMedicamentoValidator()
    {
        RuleFor(x => x.ClaveInstitucional).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("La clave institucional debe contener entre 12 y 14 dígitos.");
        RuleFor(x => x.DenominacionGenerica).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Concentracion).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Presentacion).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ViasAdministracion).NotEmpty();
        RuleForEach(x => x.ViasAdministracion).NotEmpty().MaximumLength(50);
        RuleFor(x => x.GrupoTerapeutico).MaximumLength(100);
        RuleFor(x => x.FraccionControlada)
            .Must(x => string.IsNullOrWhiteSpace(x) || new[] { "I", "II", "III", "FRACCION_I", "FRACCION_II", "FRACCION_III" }
                .Contains(x.Trim().ToUpperInvariant()))
            .WithMessage("La fracción controlada debe ser I, II, III o quedar vacía.");
    }
}

public sealed class ConfigurarMedicamentoHandler : IRequestHandler<ConfigurarMedicamentoCommand, MedicamentoAdministracionDto>
{
    private readonly IWriteDbContext _db;
    public ConfigurarMedicamentoHandler(IWriteDbContext db) => _db = db;

    public async Task<MedicamentoAdministracionDto> Handle(ConfigurarMedicamentoCommand request, CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(request.ClaveInstitucional);
        var existenteClave = await _db.Medicamentos.FirstOrDefaultAsync(m => m.ClaveInstitucional == clave, cancellationToken);
        Medicamento medicamento;
        var creado = request.Id is null;
        if (creado)
        {
            if (existenteClave is not null)
                throw new BusinessRuleException("CLAVE_INSTITUCIONAL_DUPLICADA", $"La clave '{clave}' ya existe en el catálogo.");
            medicamento = new Medicamento { FechaRegistro = DateTimeOffset.UtcNow };
            _db.Medicamentos.Add(medicamento);
        }
        else
        {
            medicamento = await _db.Medicamentos.FirstOrDefaultAsync(m => m.MedicamentoId == request.Id!.Value, cancellationToken)
                ?? throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", "No existe el medicamento que se desea actualizar.");
            if (existenteClave is not null && existenteClave.MedicamentoId != medicamento.MedicamentoId)
                throw new BusinessRuleException("CLAVE_INSTITUCIONAL_DUPLICADA", $"La clave '{clave}' pertenece a otro medicamento.");
        }

        medicamento.ClaveInstitucional = clave;
        medicamento.DenominacionGenerica = request.DenominacionGenerica.Trim();
        medicamento.Concentracion = request.Concentracion.Trim();
        medicamento.Presentacion = request.Presentacion.Trim();
        medicamento.ViasAdministracion = request.ViasAdministracion.Select(x => x.Trim().ToUpperInvariant()).Distinct().ToList();
        medicamento.GrupoTerapeutico = string.IsNullOrWhiteSpace(request.GrupoTerapeutico) ? null : request.GrupoTerapeutico.Trim();
        medicamento.FraccionControlada = NormalizarFraccion(request.FraccionControlada);
        medicamento.RequiereRedFria = request.RequiereRedFria;
        medicamento.AltoRiesgo = request.AltoRiesgo;
        medicamento.Activo = request.Activo;
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            await _db.SaveChangesAsync(ct);
            _db.BitacoraIntermodular.Add(BitacoraHelper.Crear("FAR", "FAR", TipoOperacionBitacora.CatalogoMedicamentoActualizado,
                clave, new
                {
                    medicamento.MedicamentoId,
                    medicamento.ClaveInstitucional,
                    medicamento.DenominacionGenerica,
                    medicamento.Concentracion,
                    medicamento.Presentacion,
                    medicamento.ViasAdministracion,
                    medicamento.GrupoTerapeutico,
                    medicamento.FraccionControlada,
                    medicamento.RequiereRedFria,
                    medicamento.AltoRiesgo,
                    medicamento.Activo
                }, "Los consumidores consultan estos cambios por GET; no se envían notificaciones push."));
            await _db.SaveChangesAsync(ct);
        }, cancellationToken);
        return new MedicamentoAdministracionDto(medicamento.MedicamentoId, clave, medicamento.DenominacionGenerica,
            medicamento.Concentracion, medicamento.Presentacion, medicamento.ViasAdministracion, medicamento.GrupoTerapeutico,
            medicamento.FraccionControlada, medicamento.RequiereRedFria, medicamento.AltoRiesgo, medicamento.Activo, creado);
    }

    private static string? NormalizarFraccion(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        null or "" => null,
        "FRACCION_I" => "I",
        "FRACCION_II" => "II",
        "FRACCION_III" => "III",
        var other => other
    };
}

public sealed record CambioCatalogoDto(string ClaveMedicamento, string Tipo, string Fecha, string? Detalle);
public sealed record ConsultarCambiosCatalogoQuery(DateTimeOffset? Desde) : IQuery<IReadOnlyList<CambioCatalogoDto>>;
public sealed class ConsultarCambiosCatalogoHandler : IRequestHandler<ConsultarCambiosCatalogoQuery, IReadOnlyList<CambioCatalogoDto>>
{
    private readonly IReadDbContext _db;
    public ConsultarCambiosCatalogoHandler(IReadDbContext db) => _db = db;
    public async Task<IReadOnlyList<CambioCatalogoDto>> Handle(ConsultarCambiosCatalogoQuery request, CancellationToken cancellationToken)
    {
        var query = _db.BitacoraIntermodular.Where(b => b.TipoOperacion == TipoOperacionBitacora.CatalogoMedicamentoActualizado);
        if (request.Desde.HasValue) query = query.Where(b => b.Fecha >= request.Desde.Value);
        var registros = await query.OrderBy(b => b.Fecha).ToListAsync(cancellationToken);
        return registros.Select(x => new CambioCatalogoDto(x.ReferenciaId ?? string.Empty, x.TipoOperacion,
            ContratoNormalizer.FormatearFechaHora(x.Fecha), x.Detalle)).ToList();
    }
}
