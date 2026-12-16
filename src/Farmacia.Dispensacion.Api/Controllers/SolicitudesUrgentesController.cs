using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Urgencias;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/solicitudes-urgentes")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class SolicitudesUrgentesController : ControllerBase
{
    private readonly ISender _sender;

    public SolicitudesUrgentesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-5 (CDU-07): Suministro inmediato a Carro de Paro / Sala de Choque con idempotencia (201/200).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CrearSolicitudUrgente(
        [FromBody] ContratoEnvelope<CrearSolicitudUrgenteCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("solicitudUrgente", new
        {
            result.FolioDespacho,
            result.Estado
        });

        return result.EsRepetida ? Ok(payload) : StatusCode(StatusCodes.Status201Created, payload);
    }

    /// <summary>
    /// CDU-07: Cierra la conciliación de una urgencia. Acepta el cuerpo con envoltorio del contrato (como lo manda la
    /// Web) o plano.
    /// </summary>
    [HttpPost("/api/urgencias/{folioDespacho}/conciliar")]
    public async Task<IActionResult> ConciliarUrgencia(string folioDespacho, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ConciliarUrgenciaRequest>(Request, cancellationToken);
        var usuario = User.Actor() ?? string.Empty;
        var result = await _sender.Send(new ConciliarUrgenciaCommand(
            folioDespacho, usuario, body?.Observaciones, body?.PrecintoId, body?.FechaAperturaPrecinto), cancellationToken);
        return Ok(ContratoHelper.Envolver("conciliacionUrgencia", result));
    }
}

public sealed record ConciliarUrgenciaRequest(
    string? Observaciones = null,
    string? PrecintoId = null,
    DateTimeOffset? FechaAperturaPrecinto = null);
