using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.ConfirmarEntrega;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.Recetas.Queries.ObtenerRecetaPorFolio;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record EntregarRecetaRequest(
    string? AuxiliarPersonalUuid = null,
    string? Observaciones = null,
    string? PacienteUuidConfirmado = null,
    bool IdentidadConfirmada = false);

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
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var actor = User.FindFirst("sub")?.Value ?? User.Identity?.Name;
        var result = await _sender.Send(body.Data.Attributes with { UsuarioReferencia = actor }, cancellationToken);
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

    /// <summary>
    /// CDU-04: Confirma entrega física en ventanilla, descuenta inventario y registra salida PEPS.
    /// </summary>
    [HttpPost("{folioReceta}/entregar")]
    [HttpPost("/api/dispensaciones/{folioReceta}/entregar")]
    public async Task<IActionResult> ConfirmarEntrega(
        [FromRoute] string folioReceta,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<EntregarRecetaRequest>(Request, cancellationToken);
        var result = await _sender.Send(
            new ConfirmarEntregaCommand(
                folioReceta,
                User.FindFirst("sub")?.Value ?? body?.AuxiliarPersonalUuid,
                body?.Observaciones,
                body?.PacienteUuidConfirmado,
                body?.IdentidadConfirmada ?? false),
            cancellationToken);

        return Ok(ContratoHelper.Envolver("entregaReceta", new
        {
            result.FolioReceta,
            result.EstadoReceta,
            result.EstadoDispensacion,
            result.PiezasEntregadas,
            result.FechaEntrega
        }));
    }
}
