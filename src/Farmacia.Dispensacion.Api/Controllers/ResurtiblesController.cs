using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Resurtibles;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record RegistrarEntregaResurtibleRequest(
    string? AuxiliarPersonalUuid = null,
    string? FolioReferenciaEntrega = null);

[ApiController]
[Route("api/resurtibles")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class ResurtiblesController : ControllerBase
{
    private readonly ISender _sender;

    public ResurtiblesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-03: Consulta saldo, entregas realizadas y restantes de una receta resurtible desde Réplica Read-Only.
    /// </summary>
    [HttpGet("{folioReceta}")]
    public async Task<IActionResult> ConsultarResurtible(
        [FromRoute] string folioReceta,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarResurtibleQuery(folioReceta), cancellationToken);
        return Ok(ContratoHelper.Envolver("resurtible", result));
    }

    /// <summary>
    /// CDU-03: Registra el siguiente surtimiento periódico hasta completar el total autorizado.
    /// </summary>
    [HttpPost("{folioReceta}/entregas")]
    public async Task<IActionResult> RegistrarEntrega(
        [FromRoute] string folioReceta,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<RegistrarEntregaResurtibleRequest>(Request, cancellationToken);
        var result = await _sender.Send(
            new RegistrarEntregaResurtibleCommand(folioReceta, body?.AuxiliarPersonalUuid, body?.FolioReferenciaEntrega),
            cancellationToken);

        var payload = ContratoHelper.Envolver("entregaResurtible", new
        {
            result.FolioReceta,
            result.Estado,
            result.EntregaNumero,
            result.EntregasAutorizadas,
            result.EntregasRestantes,
            result.Agotada,
            result.FoliosVales,
            result.FechaEntrega,
            result.FechaSiguienteResurtido
        });

        return result.EsRepetida ? Ok(payload) : StatusCode(StatusCodes.Status201Created, payload);
    }
}
