using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/validacion-clinica")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class ValidacionPrescripcionController : ControllerBase
{
    private readonly ISender _sender;

    public ValidacionPrescripcionController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-11: Valida dosis máxima por grupo etario y vía según la presentación, y emite las alertas visuales críticas
    /// de alto riesgo y LASA (no bloqueante, 200).
    /// </summary>
    [HttpPost("prescripcion")]
    public async Task<IActionResult> ValidarPrescripcion(
        [FromBody] ContratoEnvelope<ValidarPrescripcionCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return Ok(ContratoHelper.Envolver("validacionPrescripcion", result));
    }
}
