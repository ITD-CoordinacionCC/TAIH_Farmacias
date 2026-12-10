using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Lotes;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/lotes/bloqueos")]
[Authorize(Roles = RolesFarmacia.Supervisor)]
public sealed class LotesController : ControllerBase
{
    private readonly ISender _sender;

    public LotesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-15: Bloquea, retira o libera un lote por alerta sanitaria (201; 200 si el lote ya estaba en ese estado).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CambiarEstadoLote(
        [FromBody] ContratoEnvelope<CambiarEstadoLoteCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("bloqueoLote", new
        {
            result.FolioMovimiento,
            result.ClaveMedicamento,
            result.NumeroLote,
            result.EstadoAnterior,
            result.Estado,
            result.PiezasInmovilizadas,
            result.PiezasReservadasAfectadas,
            result.Ubicaciones
        });

        return result.EsRepetida ? Ok(payload) : StatusCode(StatusCodes.Status201Created, payload);
    }
}
