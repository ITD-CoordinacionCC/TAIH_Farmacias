using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.BajasTecnicas;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/bajas-tecnicas")]
[Authorize(Roles = RolesFarmacia.Supervisor)]
public sealed class BajasTecnicasController : ControllerBase
{
    private readonly ISender _sender;

    public BajasTecnicasController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-20: Baja técnica por caducidad, pérdida de cadena de frío o daño físico (201; 200 si se repite el folioReferencia).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> RegistrarBaja(
        [FromBody] ContratoEnvelope<RegistrarBajaTecnicaCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("bajaTecnica", ARespuestaApi(result));

        return result.EsRepetida
            ? Ok(payload)
            : CreatedAtAction(nameof(ConsultarBaja), new { folioBaja = result.FolioBaja }, payload);
    }

    /// <summary>
    /// CDU-20: Consulta el acta de una baja técnica.
    /// </summary>
    [HttpGet("{folioBaja}")]
    public async Task<IActionResult> ConsultarBaja([FromRoute] string folioBaja, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarBajaTecnicaQuery(folioBaja), cancellationToken);
        return Ok(ContratoHelper.Envolver("bajaTecnica", ARespuestaApi(result)));
    }

    private static object ARespuestaApi(BajaTecnicaResponse r) => new
    {
        r.FolioBaja,
        r.ClaveMedicamento,
        r.NumeroLote,
        r.Motivo,
        r.CantidadBaja,
        r.EstadoLote,
        r.FolioRequerimiento,
        r.Responsable,
        r.FechaBaja
    };
}
