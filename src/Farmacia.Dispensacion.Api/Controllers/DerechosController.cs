using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/derechos")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class DerechosController : ControllerBase
{
    private readonly ISender _sender;

    public DerechosController(ISender sender)
    {
        _sender = sender;
    }

    [HttpPost("validar")]
    public async Task<IActionResult> ValidarDerechos(
        [FromBody] ContratoEnvelope<ValidarDerechoCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var actor = User.Actor();
        var result = await _sender.Send(body.Data.Attributes with { UsuarioReferencia = actor }, cancellationToken);
        return Ok(ContratoHelper.Envolver("derechoPaciente", result));
    }
}
