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
[Authorize(Roles = $"{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class ResguardosController : ControllerBase
{
    private readonly ISender _sender;

    public ResguardosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-18: Asigna al custodio de la bóveda de un almacén (solo FAR_RESPONSABLE_SANITARIO) y cierra la custodia anterior.
    /// </summary>
    [HttpPost("api/custodias")]
    [Authorize(Roles = RolesFarmacia.ResponsableSanitario)]
    public async Task<IActionResult> AsignarCustodia(
        [FromBody] ContratoEnvelope<AsignarCustodiaCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("custodia", ARespuestaApi(result));
        return result.EsRepetida ? Ok(payload) : StatusCode(StatusCodes.Status201Created, payload);
    }

    /// <summary>
    /// CDU-18: Historial de custodios de bóveda de un almacén.
    /// </summary>
    [HttpGet("api/custodias")]
    public async Task<IActionResult> ConsultarCustodias([FromQuery] string? almacen, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarCustodiasQuery(almacen ?? string.Empty), cancellationToken);
        return Ok(ContratoHelper.Envolver("custodias", result.Select(ARespuestaApi)));
    }

    /// <summary>
    /// CDU-18: Asignación segura de un lote en anaquel, bóveda (controlados, con custodio) o refrigerador (red fría).
    /// </summary>
    [HttpPost("api/resguardos")]
    public async Task<IActionResult> AsignarResguardo(
        [FromBody] ContratoEnvelope<AsignarResguardoCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("resguardo", result));
    }

    private static object ARespuestaApi(CustodiaResponse c) => new
    {
        c.Almacen,
        c.Responsable,
        c.Cargo,
        c.Activa,
        c.FechaInicio,
        c.FechaFin,
        c.ResponsableAnterior
    };
}
