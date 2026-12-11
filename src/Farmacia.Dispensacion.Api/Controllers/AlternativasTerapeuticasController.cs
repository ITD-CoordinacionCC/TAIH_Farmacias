using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record ProponerAlternativaRequest(string? FolioReceta, string? ClaveOrigen, string? ClaveAlternativa, string? SolicitadoPor);
public sealed record AutorizarAlternativaRequest(string? AutorizadoPor);
public sealed record ConfigurarAlternativaRequest(
    string? ClaveOrigen, string? ClaveAlternativa, string? Justificacion,
    bool RequiereAutorizacionMedica = true, bool Activa = true);

[ApiController]
[Route("api/alternativas-terapeuticas")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario}")]
public sealed class AlternativasTerapeuticasController : ControllerBase
{
    private readonly ISender _sender;
    public AlternativasTerapeuticasController(ISender sender) => _sender = sender;

    /// <summary>CDU-25: consulta equivalentes activos con existencia disponible.</summary>
    [HttpGet]
    public async Task<IActionResult> Consultar([FromQuery] string claveOrigen, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarAlternativasTerapeuticasQuery(claveOrigen), cancellationToken);
        return Ok(ContratoHelper.Envolver("alternativasTerapeuticas", result));
    }

    /// <summary>Uso interno de Farmacia (CDU-25): equivalencias configuradas, activas e inactivas, con su identificador.</summary>
    [HttpGet("catalogo")]
    public async Task<IActionResult> ListarCatalogo([FromQuery] string? claveOrigen, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ListarAlternativasCatalogoQuery(claveOrigen), cancellationToken);
        return Ok(ContratoHelper.Envolver("alternativasCatalogo", result));
    }

    [HttpPost("catalogo")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> CrearEquivalencia(CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ConfigurarAlternativaRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new ConfigurarAlternativaCatalogoCommand(null,
            body.ClaveOrigen ?? string.Empty, body.ClaveAlternativa ?? string.Empty, body.Justificacion ?? string.Empty,
            body.RequiereAutorizacionMedica, body.Activa), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("alternativaTerapeutica", result));
    }

    [HttpPut("catalogo/{id:long}")]
    [Authorize(Roles = RolesFarmacia.Farmaceutico)]
    public async Task<IActionResult> ActualizarEquivalencia([FromRoute] long id, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ConfigurarAlternativaRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new ConfigurarAlternativaCatalogoCommand(id,
            body.ClaveOrigen ?? string.Empty, body.ClaveAlternativa ?? string.Empty, body.Justificacion ?? string.Empty,
            body.RequiereAutorizacionMedica, body.Activa), cancellationToken);
        return Ok(ContratoHelper.Envolver("alternativaTerapeutica", result));
    }

    [HttpPost("propuestas")]
    [Authorize(Roles = $"{RolesFarmacia.Farmaceutico},{RolesFarmacia.Servicio}")]
    public async Task<IActionResult> Proponer(CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ProponerAlternativaRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new ProponerAlternativaCommand(
            body.FolioReceta ?? string.Empty, body.ClaveOrigen ?? string.Empty,
            body.ClaveAlternativa ?? string.Empty, body.SolicitadoPor ?? string.Empty), cancellationToken);
        return CreatedAtAction(nameof(Consultar), new { claveOrigen = result.ClaveOrigen }, ContratoHelper.Envolver("propuestaAlternativa", result));
    }

    /// <summary>La aprobación queda registrada con identidad del prescriptor antes de modificar la receta.</summary>
    [HttpPost("propuestas/{folioPropuesta}/autorizar")]
    [Authorize(Roles = RolesFarmacia.Servicio)]
    public async Task<IActionResult> Autorizar([FromRoute] string folioPropuesta, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<AutorizarAlternativaRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new AutorizarAlternativaCommand(folioPropuesta, body.AutorizadoPor ?? string.Empty), cancellationToken);
        return Ok(ContratoHelper.Envolver("propuestaAlternativa", result));
    }
}
