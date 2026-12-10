using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Vales;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record CanjearValeRequest(
    int? CantidadAEntregar = null,
    string? PersonalUuid = null);

[ApiController]
[Route("api/vales")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class ValesController : ControllerBase
{
    private readonly ISender _sender;

    public ValesController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-05 / CDU-06: Consulta un vale por folio o código de barras desde Réplica Read-Only.
    /// </summary>
    [HttpGet("{folioVale}")]
    public async Task<IActionResult> ObtenerVale(
        [FromRoute] string folioVale,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ObtenerValeQuery(folioVale), cancellationToken);
        return Ok(ContratoHelper.Envolver("vale", result));
    }

    /// <summary>
    /// CDU-06: Canjea un vale pendiente cuando ingresa stock al inventario PEPS.
    /// </summary>
    [HttpPost("{folioVale}/canjear")]
    public async Task<IActionResult> CanjearVale(
        [FromRoute] string folioVale,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<CanjearValeRequest>(Request, cancellationToken);
        var result = await _sender.Send(
            new CanjearValeCommand(folioVale, body?.CantidadAEntregar, body?.PersonalUuid),
            cancellationToken);

        var payload = ContratoHelper.Envolver("canjeVale", new
        {
            result.FolioVale,
            result.EstadoVale,
            result.FolioReceta,
            result.EstadoReceta,
            result.CantidadEntregada,
            result.CantidadRestantePendiente,
            result.FechaCanje
        });

        return Ok(payload);
    }
}
