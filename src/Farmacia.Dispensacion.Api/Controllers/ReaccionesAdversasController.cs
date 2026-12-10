using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.ReaccionesAdversas;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record EvaluarReaccionAdversaRequest(
    string? Estado,
    string? Causalidad,
    string? PersonalUuid,
    string? Observaciones);

[ApiController]
[Route("api/reacciones-adversas")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Farmaceutico}")]
public sealed class ReaccionesAdversasController : ControllerBase
{
    private readonly ISender _sender;

    public ReaccionesAdversasController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-11 (CDU-14): Registra una sospecha de reacción adversa a medicamento con idempotencia (201/200).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> RegistrarReaccionAdversa(
        [FromBody] ContratoEnvelope<RegistrarReaccionAdversaCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("reaccionAdversa", new
        {
            result.FolioSram,
            result.Estado
        });

        return result.EsRepetida
            ? Ok(payload)
            : CreatedAtAction(nameof(ConsultarReaccionAdversa), new { folioSram = result.FolioSram }, payload);
    }

    /// <summary>
    /// FAR-12 (CDU-14): Consulta el resultado de evaluación de una SRAM en la réplica de lectura.
    /// </summary>
    [HttpGet("{folioSram}")]
    public async Task<IActionResult> ConsultarReaccionAdversa(
        [FromRoute] string folioSram,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarReaccionAdversaQuery(folioSram), cancellationToken);
        return Ok(ContratoHelper.Envolver("reaccionAdversa", result));
    }

    /// <summary>
    /// Uso interno de Farmacia (CDU-14): el farmacéutico confirma o descarta la SRAM con su causalidad.
    /// </summary>
    [HttpPut("{folioSram}/evaluacion")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> EvaluarReaccionAdversa(
        [FromRoute] string folioSram,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<EvaluarReaccionAdversaRequest>(Request, cancellationToken)
                   ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);

        var result = await _sender.Send(
            new EvaluarReaccionAdversaCommand(folioSram, body.Estado ?? string.Empty, body.Causalidad, body.PersonalUuid, body.Observaciones),
            cancellationToken);

        return Ok(ContratoHelper.Envolver("reaccionAdversa", new
        {
            result.FolioSram,
            result.Estado,
            result.Causalidad
        }));
    }
}
