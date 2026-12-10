using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.CondicionesAmbientales;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/condiciones-ambientales")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class CondicionesAmbientalesController : ControllerBase
{
    private readonly ISender _sender;

    public CondicionesAmbientalesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-18: Registra humedad relativa y temperatura ambiente; fuera de norma responde DESVIACION con sus alertas.
    /// </summary>
    [HttpPost("lecturas")]
    public async Task<IActionResult> RegistrarLectura(
        [FromBody] ContratoEnvelope<RegistrarLecturaAmbientalCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("lecturaAmbiental", result));
    }

    /// <summary>
    /// CDU-18: Historial de lecturas ambientales y desviaciones.
    /// </summary>
    [HttpGet("lecturas")]
    public async Task<IActionResult> ConsultarLecturas(
        [FromQuery] string? almacen,
        [FromQuery] DateTime? desde,
        [FromQuery] DateTime? hasta,
        [FromQuery] bool soloAlertas,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarLecturasAmbientalesQuery(almacen, desde, hasta, soloAlertas), cancellationToken);
        return Ok(ContratoHelper.Envolver("lecturasAmbientales", result));
    }

    /// <summary>
    /// CDU-18: Verifica y documenta la protección lumínica de un lote fotosensible (CONFORME / NO_CONFORME).
    /// </summary>
    [HttpPost("fotoproteccion")]
    [Authorize(Roles = $"{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
    public async Task<IActionResult> VerificarFotoproteccion(
        [FromBody] ContratoEnvelope<VerificarFotoproteccionCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("verificacionFotoproteccion", result));
    }
}
