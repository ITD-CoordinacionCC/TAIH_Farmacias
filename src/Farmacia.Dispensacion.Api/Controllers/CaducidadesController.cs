using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Caducidades;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/caducidades")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class CaducidadesController : ControllerBase
{
    private readonly ISender _sender;

    public CaducidadesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-19: Semáforo de caducidades (VERDE &gt; 6 meses, AMARILLO 3-6, ROJO &lt; 3, CADUCADO) del stock activo.
    /// </summary>
    [HttpGet("semaforo")]
    public async Task<IActionResult> ConsultarSemaforo(
        [FromQuery] string? color,
        [FromQuery] string? claveMedicamento,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarSemaforoCaducidadesQuery(color, claveMedicamento), cancellationToken);
        return Ok(ContratoHelper.Envolver("semaforoCaducidades", result));
    }
}
