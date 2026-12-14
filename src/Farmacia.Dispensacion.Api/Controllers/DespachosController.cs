using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Despachos;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record ConfirmarSalidaDespachoRequest(string? RecibidoPor = null);
public sealed record ConciliarConsumoKitRequest(string HojaConsumoReferencia, IReadOnlyList<PartidaConsumoTransoperatorio>? Partidas);
public sealed record CancelarSnapshotSduRequest(string Motivo);

[ApiController]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class DespachosController : ControllerBase
{
    private readonly ISender _sender;

    public DespachosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-6 (CDU-08): Solicitud de Dosis Unitaria (SDU) o Kit Quirúrgico y Anestésico (QX) con idempotencia (201/200).
    /// </summary>
    [HttpPost("api/despachos-hospitalarios")]
    public async Task<IActionResult> CrearDespachoHospitalario(
        [FromBody] ContratoEnvelope<CrearDespachoHospitalarioCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("despachoHospitalario", new
        {
            result.FolioDespacho,
            result.Estado,
            result.ObservacionesClinicas
        });

        return result.EsRepetida
            ? Ok(payload)
            : CreatedAtAction(nameof(ConsultarDespachoHospitalario), new { folioDespacho = result.FolioDespacho }, payload);
    }

    /// <summary>
    /// FAR-7: Consulta estado de despacho hospitalario (FAR-DSP-*) o urgente (FAR-URG-*) en Réplica Read-Only.
    /// </summary>
    [HttpGet("api/despachos-hospitalarios/{folioDespacho}")]
    public async Task<IActionResult> ConsultarDespachoHospitalario(
        [FromRoute] string folioDespacho,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarDespachoHospitalarioQuery(folioDespacho), cancellationToken);
        return Ok(ContratoHelper.Envolver("despachoHospitalario", result));
    }

    /// <summary>
    /// Confirma la entrega física de un despacho hospitalario o especializado y descuenta la reserva PEPS.
    /// </summary>
    [HttpPost("api/despachos-hospitalarios/{folioDespacho}/despachar")]
    [HttpPost("api/despachos-especializados/{folioDespacho}/despachar")]
    public async Task<IActionResult> ConfirmarSalidaDespacho(
        [FromRoute] string folioDespacho,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ConfirmarSalidaDespachoRequest>(Request, cancellationToken);
        var result = await _sender.Send(
            new ConfirmarSalidaDespachoCommand(folioDespacho, body?.RecibidoPor),
            cancellationToken);

        return Ok(ContratoHelper.Envolver("despachoHospitalario", new
        {
            result.FolioDespacho,
            result.Estado,
            result.FechaDespacho
        }));
    }

    [HttpPost("api/despachos-hospitalarios/{folioDespacho}/conciliar-consumo")]
    public async Task<IActionResult> ConciliarConsumoKit(
        [FromRoute] string folioDespacho,
        [FromBody] ContratoEnvelope<ConciliarConsumoKitRequest> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var actor = User.FindFirst("sub")?.Value ?? User.Identity?.Name ?? string.Empty;
        var result = await _sender.Send(new ConciliarConsumoKitCommand(
            folioDespacho,
            body.Data.Attributes.HojaConsumoReferencia,
            actor,
            body.Data.Attributes.Partidas ?? []), cancellationToken);
        return Ok(ContratoHelper.Envolver("conciliacionKit", result));
    }

    [HttpPost("api/despachos-hospitalarios/{folioDespacho}/cancelar-snapshot")]
    public async Task<IActionResult> CancelarSnapshotSdu(
        [FromRoute] string folioDespacho,
        [FromBody] ContratoEnvelope<CancelarSnapshotSduRequest> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var actor = User.FindFirst("sub")?.Value ?? User.Identity?.Name ?? string.Empty;
        var result = await _sender.Send(new CancelarSnapshotSduCommand(folioDespacho, actor, body.Data.Attributes.Motivo), cancellationToken);
        return Ok(ContratoHelper.Envolver("despachoHospitalario", result));
    }

    /// <summary>
    /// FAR-8 (CDU-27): Despacho especializado para Imagenología y Banco de Sangre (201/200).
    /// </summary>
    [HttpPost("api/despachos-especializados")]
    public async Task<IActionResult> CrearDespachoEspecializado(
        [FromBody] ContratoEnvelope<CrearDespachoEspecializadoCommand> body,
        CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
        {
            throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        }

        var result = await _sender.Send(body.Data.Attributes, cancellationToken);
        var payload = ContratoHelper.Envolver("despachoEspecializado", new
        {
            result.FolioDespacho,
            result.Estado,
            result.NumeroLote,
            result.FechaCaducidad
        });

        return result.EsRepetida
            ? Ok(payload)
            : CreatedAtAction(nameof(ConsultarDespachoEspecializado), new { folioDespacho = result.FolioDespacho }, payload);
    }

    /// <summary>
    /// FAR-9: Consulta estado de despacho especializado en Réplica Read-Only.
    /// </summary>
    [HttpGet("api/despachos-especializados/{folioDespacho}")]
    public async Task<IActionResult> ConsultarDespachoEspecializado(
        [FromRoute] string folioDespacho,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarDespachoEspecializadoQuery(folioDespacho), cancellationToken);
        return Ok(ContratoHelper.Envolver("despachoEspecializado", result));
    }
}
