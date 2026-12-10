using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.LibroControl;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/libro-control")]
[Authorize(Roles = $"{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class LibroControlController : ControllerBase
{
    private readonly ISender _sender;

    public LibroControlController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-13: Asiento inmutable en el Libro Oficial de Narcóticos (solo FAR_RESPONSABLE_SANITARIO).
    /// No existen rutas para modificar ni borrar asientos.
    /// </summary>
    [HttpPost("asientos")]
    [Authorize(Roles = RolesFarmacia.ResponsableSanitario)]
    public async Task<IActionResult> RegistrarAsiento(
        [FromBody] ContratoEnvelope<RegistrarAsientoLibroCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("asientoLibroControl", result));
    }

    /// <summary>
    /// CDU-13: Consulta los asientos de un medicamento controlado con su saldo continuo.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ConsultarLibro(
        [FromQuery] string? claveMedicamento,
        [FromQuery] string? numeroLote,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarLibroControlQuery(claveMedicamento ?? string.Empty, numeroLote), cancellationToken);
        return Ok(ContratoHelper.Envolver("asientosLibroControl", result));
    }
}
