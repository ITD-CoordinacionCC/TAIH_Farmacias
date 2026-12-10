using Farmacia.Dispensacion.Application.Common.Models;
using FluentValidation;

namespace Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;

public sealed class ConsultarExistenciasValidator : AbstractValidator<ConsultarExistenciasQuery>
{
    public ConsultarExistenciasValidator()
    {
        RuleFor(x => x.ClaveMedicamento)
            .NotEmpty().WithMessage("La clave del medicamento (claveMedicamento) es obligatoria.")
            .Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("La clave institucional debe contener entre 12 y 14 dígitos numéricos (acepta con o sin puntos/guiones).");
    }
}
