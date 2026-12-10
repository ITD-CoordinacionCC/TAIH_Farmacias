using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Existencias.Queries.ConsultarExistencias;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/existencias")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class ExistenciasController : ControllerBase
{
    private readonly ISender _sender;

    public ExistenciasController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-2: Consulta de existencias disponibles desde Réplica Read-Only y caché L1.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ConsultarExistencias(
        [FromQuery] string claveMedicamento,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarExistenciasQuery(claveMedicamento), cancellationToken);
        return Ok(ContratoHelper.Envolver("existencia", result));
    }
}
