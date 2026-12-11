using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.Requerimientos;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record ActualizarEstadoRequerimientoRequest(string? Estado, string? PersonalUuid, string? Observaciones);

public sealed record EnviarRequerimientoRequest(string? PersonalUuid);

[ApiController]
[Route("api/requerimientos")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class RequerimientosController : ControllerBase
{
    private const string RolesGestion = $"{RolesFarmacia.Auxiliar},{RolesFarmacia.Supervisor}";

    private readonly ISender _sender;

    public RequerimientosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CDU-21: Bitácora de requerimientos (qué pedir) filtrable por módulo destino, estado, prioridad y origen.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ConsultarRequerimientos(
        [FromQuery] string? moduloDestino,
        [FromQuery] string? estado,
        [FromQuery] string? prioridad,
        [FromQuery] string? origen,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarRequerimientosQuery(moduloDestino, estado, prioridad, origen), cancellationToken);
        return Ok(ContratoHelper.Envolver("requerimientos", result.Select(ARespuestaApi)));
    }

    /// <summary>
    /// CDU-21: Un requerimiento con su historial de atención.
    /// </summary>
    [HttpGet("{folioRequerimiento}")]
    public async Task<IActionResult> ConsultarRequerimiento(
        [FromRoute] string folioRequerimiento,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarRequerimientoQuery(folioRequerimiento), cancellationToken);
        return Ok(ContratoHelper.Envolver("requerimiento", ARespuestaApi(result)));
    }

    /// <summary>CDU-24: consulta el estado de Almacén y la disponibilidad local de vales después de la recepción.</summary>
    [HttpGet("{folioRequerimiento}/seguimiento-almacen")]
    public async Task<IActionResult> ConsultarSeguimientoAlmacen(
        [FromRoute] string folioRequerimiento, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarSeguimientoResurtidoQuery(folioRequerimiento), cancellationToken);
        return Ok(ContratoHelper.Envolver("seguimientoResurtido", result));
    }

    /// <summary>
    /// CDU-21: Actualiza el estado de atención (ENVIADO, EN_PROCESO, ATENDIDO, CANCELADO).
    /// </summary>
    [HttpPut("{folioRequerimiento}/estado")]
    [Authorize(Roles = RolesGestion)]
    public async Task<IActionResult> ActualizarEstado(
        [FromRoute] string folioRequerimiento,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ActualizarEstadoRequerimientoRequest>(Request, cancellationToken)
                   ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);

        var result = await _sender.Send(
            new ActualizarEstadoRequerimientoCommand(folioRequerimiento, body.Estado ?? string.Empty, body.PersonalUuid, body.Observaciones),
            cancellationToken);
        return Ok(ContratoHelper.Envolver("requerimiento", ARespuestaApi(result)));
    }

    /// <summary>
    /// CDU-21: Envía a Almacén General un requerimiento de medicamento PENDIENTE.
    /// </summary>
    [HttpPost("{folioRequerimiento}/envio")]
    [Authorize(Roles = RolesGestion)]
    public async Task<IActionResult> EnviarAlmacen(
        [FromRoute] string folioRequerimiento,
        CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<EnviarRequerimientoRequest>(Request, cancellationToken);
        var result = await _sender.Send(new EnviarRequerimientoAlmacenCommand(folioRequerimiento, body?.PersonalUuid), cancellationToken);
        return Ok(ContratoHelper.Envolver("requerimiento", ARespuestaApi(result)));
    }

    private static object ARespuestaApi(RequerimientoResponse r) => new
    {
        r.FolioRequerimiento,
        r.Origen,
        r.ModuloDestino,
        r.Prioridad,
        r.Estado,
        r.ClaveMedicamento,
        r.Cantidad,
        r.Motivo,
        r.Referencia,
        r.FolioExterno,
        r.FechaRegistro,
        r.FechaActualizacion,
        r.Historial
    };
}
