using FluentValidation;

namespace Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;

public sealed class RecibirRecetaValidator : AbstractValidator<RecibirRecetaCommand>
{
    private static readonly string[] ModulosValidos = ["CE", "URG", "HOS", "QX", "FAR", "OTRO"];

    public RecibirRecetaValidator()
    {
        RuleFor(x => x.ModuloOrigen)
            .NotEmpty().WithMessage("El moduloOrigen es obligatorio.")
            .Must(m => ModulosValidos.Contains(m.Trim().ToUpperInvariant()))
            .WithMessage("El moduloOrigen no es un código de módulo válido.");

        RuleFor(x => x.FolioReferencia)
            .NotEmpty().WithMessage("El folioReferencia es obligatorio.")
            .MaximumLength(50);

        RuleFor(x => x.PacienteUuid)
            .NotEmpty().WithMessage("El pacienteUuid es obligatorio.")
            .MaximumLength(100);

        RuleFor(x => x.CedulaMedico)
            .NotEmpty().WithMessage("La cédula profesional del médico (cedulaMedico) es obligatoria.")
            .MaximumLength(50);

        RuleFor(x => x.TipoReceta)
            .Must(t => t is "ORDINARIA" or "RESURTIBLE")
            .WithMessage("El tipoReceta debe ser ORDINARIA o RESURTIBLE.");

        RuleFor(x => x.EntregasAutorizadas)
            .Must((cmd, e) => cmd.TipoReceta != "RESURTIBLE" || (e is >= 2 and <= 6))
            .WithMessage("Para una receta RESURTIBLE, entregasAutorizadas debe estar entre 2 y 6.");

        RuleFor(x => x.AlergiasValidadasExpediente)
            .Equal(true)
            .WithMessage("El módulo clínico emisor debe confirmar alergiasValidadasExpediente = true antes de enviar a Farmacia.");

        RuleFor(x => x.Partidas)
            .NotEmpty().WithMessage("La receta debe incluir al menos un medicamento en partidas.");

        RuleForEach(x => x.Partidas).ChildRules(partida =>
        {
            partida.RuleFor(p => p.ClaveMedicamento)
                .NotEmpty()
                .Matches("^[0-9]{12,14}$")
                .WithMessage("Cada claveMedicamento debe tener entre 12 y 14 dígitos.");
            partida.RuleFor(p => p.Dosis).NotEmpty().MaximumLength(100);
            partida.RuleFor(p => p.ViaAdministracion).NotEmpty().MaximumLength(80);
            partida.RuleFor(p => p.CantidadSolicitada).GreaterThan(0);
        });
    }
}
