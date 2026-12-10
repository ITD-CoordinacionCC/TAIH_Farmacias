using FluentValidation;

namespace Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;

public sealed class ValidarDerechoValidator : AbstractValidator<ValidarDerechoCommand>
{
    public ValidarDerechoValidator()
    {
        RuleFor(x => x.PacienteUuid)
            .NotEmpty().WithMessage("El identificador del paciente (pacienteUuid) es obligatorio.")
            .MaximumLength(100);

        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.NumeroCedulaTrabajoSocial) || !string.IsNullOrWhiteSpace(x.NssCurp))
            .WithMessage("Debe proporcionar al menos el número de cédula de Trabajo Social o el NSS/CURP.");
    }
}
