using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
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

    [HttpGet("reglas-dosis-maximas")]
    public async Task<IActionResult> ListarReglasDosis(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ListarReglasDosisQuery(), cancellationToken);
        return Ok(ContratoHelper.Envolver("reglasDosisMaximas", result));
    }

    [HttpGet("alertas-lasa")]
    public async Task<IActionResult> ListarAlertasLasa(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ListarAlertasLasaQuery(), cancellationToken);
        return Ok(ContratoHelper.Envolver("alertasLasa", result));
    }

    [HttpPost("reglas-interacciones")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ConfigurarReglaInteraccion(
        [FromBody] ContratoEnvelope<ConfigurarReglaInteraccionCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = null }, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("reglaInteraccion", result));
    }

    [HttpPut("reglas-interacciones/{id:long}")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ActualizarReglaInteraccion(
        [FromRoute] long id, [FromBody] ContratoEnvelope<ConfigurarReglaInteraccionCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = id }, cancellationToken);
        return Ok(ContratoHelper.Envolver("reglaInteraccion", result));
    }

    [HttpPost("reglas-dosis-maximas")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ConfigurarReglaDosis(
        [FromBody] ContratoEnvelope<ConfigurarReglaDosisCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = null }, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("reglaDosisMaxima", result));
    }

    [HttpPut("reglas-dosis-maximas/{id:long}")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ActualizarReglaDosis(
        [FromRoute] long id, [FromBody] ContratoEnvelope<ConfigurarReglaDosisCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = id }, cancellationToken);
        return Ok(ContratoHelper.Envolver("reglaDosisMaxima", result));
    }

    [HttpPost("alertas-lasa")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ConfigurarAlertaLasa(
        [FromBody] ContratoEnvelope<ConfigurarAlertaLasaCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = null }, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("alertaLasa", result));
    }

    [HttpPut("alertas-lasa/{id:long}")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ActualizarAlertaLasa(
        [FromRoute] long id, [FromBody] ContratoEnvelope<ConfigurarAlertaLasaCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = id }, cancellationToken);
        return Ok(ContratoHelper.Envolver("alertaLasa", result));
    }
}
