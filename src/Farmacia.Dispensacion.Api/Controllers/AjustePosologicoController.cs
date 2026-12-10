using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record DecidirAjusteRequest(string? Decision, string? PersonalUuid, string? Motivo);

[ApiController]
[Route("api/validacion-clinica/ajuste-posologico")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class AjustePosologicoController : ControllerBase
{
    private readonly ISender _sender;

    public AjustePosologicoController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-12: Evalúa la función renal y hepática del paciente de una receta y sugiere el ajuste de dosis.
    /// 201 si generó una sugerencia pendiente de decisión; 200 si no hizo falta ajuste o no hay laboratorios.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Evaluar(
        [FromBody] ContratoEnvelope<EvaluarAjustePosologicoCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("ajustePosologico", ARespuestaApi(result));
        return result.FolioAjuste is null
            ? Ok(payload)
            : CreatedAtAction(nameof(Consultar), new { folioAjuste = result.FolioAjuste }, payload);
    }

    /// <summary>
    /// CDU-12: Consulta una sugerencia de ajuste y su decisión.
    /// </summary>
    [HttpGet("{folioAjuste}")]
    public async Task<IActionResult> Consultar([FromRoute] string folioAjuste, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarAjustePosologicoQuery(folioAjuste), cancellationToken);
        return Ok(ContratoHelper.Envolver("ajustePosologico", ARespuestaApi(result)));
    }

    /// <summary>
    /// CDU-12: El farmacéutico registra si acepta o rechaza la sugerencia (solo FAR_FARMACEUTICO).
    /// </summary>
    [HttpPut("{folioAjuste}/decision")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> Decidir([FromRoute] string folioAjuste, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<DecidirAjusteRequest>(Request, cancellationToken)
                   ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);

        var result = await _sender.Send(
            new DecidirAjustePosologicoCommand(folioAjuste, body.Decision ?? string.Empty, body.PersonalUuid ?? string.Empty, body.Motivo),
            cancellationToken);
        return Ok(ContratoHelper.Envolver("ajustePosologico", ARespuestaApi(result)));
    }

    private static object ARespuestaApi(AjustePosologicoResponse r) => new
    {
        r.FolioAjuste,
        r.FolioReceta,
        r.Estado,
        r.OrigenLaboratorios,
        r.FuncionRenal,
        r.FuncionHepatica,
        r.Laboratorios,
        r.Sugerencias,
        r.Decision,
        r.DecididoPor,
        r.MotivoDecision,
        r.FechaEvaluacion
    };
}
