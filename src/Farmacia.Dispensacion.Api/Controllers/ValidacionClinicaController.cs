using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/validacion-clinica")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class ValidacionClinicaController : ControllerBase
{
    private readonly ISender _sender;

    public ValidacionClinicaController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Issue #11: Evalúa interacciones medicamentosas y duplicidades terapéuticas de forma no bloqueante.
    /// </summary>
    [HttpPost("interacciones")]
    public async Task<IActionResult> EvaluarInteracciones(
        [FromBody] ContratoEnvelope<EvaluarInteraccionesCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return Ok(ContratoHelper.Envolver("evaluacionClinica", result));
    }

    /// <summary>
    /// Issue #11: Consulta evaluaciones clínicas registradas para una receta desde la Réplica Read-Only.
    /// </summary>
    [HttpGet("evaluaciones/{folioReceta}")]
    public async Task<IActionResult> ConsultarEvaluaciones(
        [FromRoute] string folioReceta,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarEvaluacionesRecetaQuery(folioReceta), cancellationToken);
        return Ok(ContratoHelper.Envolver("evaluacionesClinicas", result));
    }

    /// <summary>
    /// Issue #11: Lista el catálogo de reglas activas de interacción medicamento-medicamento desde la Réplica Read-Only.
    /// </summary>
    [HttpGet("reglas-interacciones")]
    public async Task<IActionResult> ListarReglasInteracciones(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ListarReglasInteraccionesQuery(), cancellationToken);
        return Ok(ContratoHelper.Envolver("reglasInteracciones", result));
    }
}
