using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.Recetas.Queries.ObtenerRecetaPorFolio;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/recetas")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class RecetasController : ControllerBase
{
    private readonly ISender _sender;

    public RecetasController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-3: Recibe y procesa receta médica con idempotencia (201 nueva, 200 repetida).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> RecibirReceta(
        [FromBody] ContratoEnvelope<RecibirRecetaCommand> body,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("receta", new
        {
            result.FolioReceta,
            result.Estado,
            result.FoliosVales,
            result.ObservacionesClinicas,
            result.MotivoRechazo
        });

        return result.EsRepetida
            ? Ok(payload)
            : CreatedAtAction(nameof(ObtenerRecetaPorFolio), new { folioReceta = result.FolioReceta }, payload);
    }

    /// <summary>
    /// FAR-4: Consulta el estado de una receta y sus vales desde Réplica Read-Only.
    /// </summary>
    [HttpGet("{folioReceta}")]
    public async Task<IActionResult> ObtenerRecetaPorFolio(
        [FromRoute] string folioReceta,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ObtenerRecetaPorFolioQuery(folioReceta), cancellationToken);
        return Ok(ContratoHelper.Envolver("receta", result));
    }
}
