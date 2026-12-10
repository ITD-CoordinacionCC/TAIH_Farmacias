using Farmacia.Dispensacion.Application.Common.Models;
using FluentValidation;

namespace Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;

public sealed class RecibirRecetaValidator : AbstractValidator<RecibirRecetaCommand>
{
    public RecibirRecetaValidator()
    {
        RuleFor(x => x.ModuloOrigen)
            .NotEmpty().WithMessage("El moduloOrigen es obligatorio.")
            .Must(ContratoNormalizer.EsModuloValido)
            .WithMessage("El moduloOrigen no es un código de módulo válido.");

        RuleFor(x => x.FolioReferencia)
            .NotEmpty().WithMessage("El folioReferencia es obligatorio.")
            .MaximumLength(50);

        RuleFor(x => x.PacienteUuid)
            .NotEmpty().WithMessage("El pacienteUuid es obligatorio.")
            .MaximumLength(100);

        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.CedulaMedico) || !string.IsNullOrWhiteSpace(x.MedicoPersonalUuid))
            .WithMessage("Debe proporcionar cedulaMedico o medicoPersonalUuid para identificar al médico prescriptor.");

        RuleFor(x => x.CedulaMedico)
            .MaximumLength(50);

        RuleFor(x => x.TipoReceta)
            .Must(t => t?.Trim().ToUpperInvariant() is "ORDINARIA" or "RESURTIBLE")
            .WithMessage("El tipoReceta debe ser ORDINARIA o RESURTIBLE.");

        RuleFor(x => x.EntregasAutorizadas)
            .Must((cmd, e) => cmd.TipoReceta?.Trim().ToUpperInvariant() != "RESURTIBLE" || (e is >= 2 and <= 6))
            .WithMessage("Para una receta RESURTIBLE, entregasAutorizadas debe estar entre 2 y 6.");

        RuleFor(x => x.AlergiasValidadasExpediente)
            .Must(v => v != false)
            .WithMessage("El módulo clínico emisor no puede enviar alergiasValidadasExpediente = false hacia Farmacia.");

        RuleFor(x => x.Partidas)
            .NotEmpty().WithMessage("La receta debe incluir al menos un medicamento en partidas.");

        RuleForEach(x => x.Partidas).ChildRules(partida =>
        {
            partida.RuleFor(p => p.ClaveMedicamento)
                .NotEmpty()
                .Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("Cada claveMedicamento debe tener entre 12 y 14 dígitos (con o sin puntos/guiones).");
            partida.RuleFor(p => p.Dosis).NotEmpty().MaximumLength(100);
            partida.RuleFor(p => p.ViaAdministracion).NotEmpty().MaximumLength(80);
            partida.RuleFor(p => p.CantidadSolicitada).GreaterThan(0);
        });
    }
}
