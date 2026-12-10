using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.CadenaFrio;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/cadena-frio/lecturas")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class CadenaFrioController : ControllerBase
{
    private readonly ISender _sender;

    public CadenaFrioController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-17: Registra una lectura de temperatura; fuera de 2-8 °C dispara la alarma de excursión térmica.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> RegistrarLectura(
        [FromBody] ContratoEnvelope<RegistrarLecturaFrioCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("lecturaCadenaFrio", result));
    }

    /// <summary>
    /// CDU-17: Historial auditable de lecturas y alertas térmicas (réplica de lectura).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ConsultarLecturas(
        [FromQuery] string? almacen,
        [FromQuery] DateTime? desde,
        [FromQuery] DateTime? hasta,
        [FromQuery] bool soloAlertas,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarLecturasFrioQuery(almacen, desde, hasta, soloAlertas), cancellationToken);
        return Ok(ContratoHelper.Envolver("lecturasCadenaFrio", result));
    }
}
