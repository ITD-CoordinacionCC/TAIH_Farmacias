using FluentValidation;

namespace Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;

public sealed class ConsultarExistenciasValidator : AbstractValidator<ConsultarExistenciasQuery>
{
    public ConsultarExistenciasValidator()
    {
        RuleFor(x => x.ClaveMedicamento)
            .NotEmpty().WithMessage("La clave del medicamento (claveMedicamento) es obligatoria.")
            .Matches("^[0-9]{12,14}$").WithMessage("La clave institucional debe contener entre 12 y 14 dígitos numéricos.");
    }
}
