using FluentValidation;

namespace Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;

public sealed class ValidarDerechoValidator : AbstractValidator<ValidarDerechoCommand>
{
    public ValidarDerechoValidator()
    {
        RuleFor(x => x.PacienteUuid)
            .NotEmpty().WithMessage("El identificador del paciente (pacienteUuid) es obligatorio.")
            .MaximumLength(100);
    }
}
