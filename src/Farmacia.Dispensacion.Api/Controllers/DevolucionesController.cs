using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Devoluciones;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/devoluciones")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class DevolucionesController : ControllerBase
{
    private readonly ISender _sender;

    public DevolucionesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-10 (CDU-09): Registra devolución y conciliación (reingreso PEPS si íntegro, merma si dañado/caducado) con idempotencia (201/200).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> RegistrarDevolucion(
        [FromBody] ContratoEnvelope<RegistrarDevolucionCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("devolucionMedicacion", new
        {
            result.FolioDevolucion,
            result.Estado
        });

        return result.EsRepetida ? Ok(payload) : StatusCode(StatusCodes.Status201Created, payload);
    }
}
