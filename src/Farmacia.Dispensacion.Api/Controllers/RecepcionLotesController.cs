using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.RecepcionLotes;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/recepciones-lotes")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Supervisor}")]
public sealed class RecepcionLotesController : ControllerBase
{
    private readonly ISender _sender;

    public RecepcionLotesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-26: Recepción técnica de una salida de Almacén. Ingresa los lotes aceptados, levanta acta de rechazo
    /// y envía el acuse a Almacén (201; 200 si la salida ya se había recibido).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> RecibirLotes(
        [FromBody] ContratoEnvelope<RecibirLotesCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("recepcionLotes", ARespuestaApi(result));

        return result.EsRepetida
            ? Ok(payload)
            : CreatedAtAction(nameof(ConsultarRecepcion), new { folioRecepcion = result.FolioRecepcion }, payload);
    }

    /// <summary>
    /// CDU-26: Consulta una recepción técnica y su acta de rechazo.
    /// </summary>
    [HttpGet("{folioRecepcion}")]
    public async Task<IActionResult> ConsultarRecepcion(
        [FromRoute] string folioRecepcion,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarRecepcionLotesQuery(folioRecepcion), cancellationToken);
        return Ok(ContratoHelper.Envolver("recepcionLotes", ARespuestaApi(result)));
    }

    private static object ARespuestaApi(RecepcionLotesResponse r) => new
    {
        r.FolioRecepcion,
        r.FolioSolicitud,
        r.FolioSalida,
        r.Estado,
        r.FolioActaRechazo,
        r.AcuseAlmacen,
        r.FechaRecepcion,
        r.Partidas
    };
}
