using Farmacia.Dispensacion.Api.Extensions;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

public sealed record EstadoEnvioRequest(string? Usuario, string? Observaciones = null);

[ApiController]
[Route("api/bitacora-envios")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor}")]
public sealed class BitacoraEnviosController : ControllerBase
{
    private readonly ISender _sender;
    public BitacoraEnviosController(ISender sender) => _sender = sender;

    /// <summary>CDU-22: consulta los envíos y su historial auditable.</summary>
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? estado, CancellationToken cancellationToken)
    {
        var items = await _sender.Send(new ConsultarEnviosIntermodularesQuery(estado), cancellationToken);
        return Ok(ContratoHelper.Envolver("envios", items));
    }

    [HttpGet("{folio}")]
    public async Task<IActionResult> Consultar([FromRoute] string folio, CancellationToken cancellationToken)
    {
        var item = await _sender.Send(new ConsultarEnvioIntermodularQuery(folio), cancellationToken);
        return Ok(ContratoHelper.Envolver("envio", item));
    }

    [HttpPost("{folio}/transito")]
    public async Task<IActionResult> MarcarTransito([FromRoute] string folio, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<EstadoEnvioRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var item = await _sender.Send(new MarcarEnvioEnTransitoCommand(folio, body.Usuario ?? string.Empty, body.Observaciones), cancellationToken);
        return Ok(ContratoHelper.Envolver("envio", item));
    }

    [HttpPost("{folio}/acuse")]
    public async Task<IActionResult> RegistrarAcuse([FromRoute] string folio, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<EstadoEnvioRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var item = await _sender.Send(new RegistrarAcuseEnvioCommand(folio, body.Usuario ?? string.Empty, body.Observaciones), cancellationToken);
        return Ok(ContratoHelper.Envolver("envio", item));
    }
}

public sealed record IniciarAuditoriaRequest(long AlmacenId, string? UbicacionFisica, string? CreadoPor);
public sealed record ConteoInventarioRequest(string? PersonalUuid, IReadOnlyList<RegistrarConteoItem>? Conteos);

[ApiController]
[Route("api/auditorias-inventario")]
[Authorize(Roles = $"{RolesFarmacia.Supervisor},{RolesFarmacia.Servicio}")]
public sealed class AuditoriasInventarioController : ControllerBase
{
    private readonly ISender _sender;
    public AuditoriasInventarioController(ISender sender) => _sender = sender;

    /// <summary>CDU-29: genera una hoja de conteo sin mostrar el saldo teórico.</summary>
    [HttpPost]
    public async Task<IActionResult> Iniciar(CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<IniciarAuditoriaRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new IniciarAuditoriaInventarioCommand(body.AlmacenId, body.UbicacionFisica, body.CreadoPor), cancellationToken);
        return CreatedAtAction(nameof(Consultar), new { folio = result.Folio }, ContratoHelper.Envolver("hojaAuditoria", result));
    }

    [HttpGet("{folio}")]
    public async Task<IActionResult> Consultar([FromRoute] string folio, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarHojaAuditoriaQuery(folio), cancellationToken);
        return Ok(ContratoHelper.Envolver("hojaAuditoria", result));
    }

    [HttpPost("{folio}/conteos")]
    public async Task<IActionResult> RegistrarConteos([FromRoute] string folio, CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ConteoInventarioRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new RegistrarConteoInventarioCommand(folio, body.PersonalUuid, body.Conteos ?? []), cancellationToken);
        return Ok(ContratoHelper.Envolver("hojaAuditoria", result));
    }
}

public sealed record TransferenciaInternaRequest(
    long LoteId, long AlmacenOrigenId, long AlmacenDestinoId, int Cantidad, string? ReferenciaUnica, string? PersonalUuid);
public sealed record ConsumoCarroRequest(
    long AlmacenDestinoId, string? ReferenciaConsumo, string? PersonalUuid, IReadOnlyList<PartidaConsumoCarro>? Partidas);

[ApiController]
[Route("api/traspasos-internos")]
[Authorize(Roles = $"{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.Supervisor},{RolesFarmacia.Servicio}")]
public sealed class TraspasosInternosController : ControllerBase
{
    private readonly ISender _sender;
    public TraspasosInternosController(ISender sender) => _sender = sender;

    /// <summary>CDU-31: descuenta y suma existencias del lote en una transacción.</summary>
    [HttpPost]
    public async Task<IActionResult> Transferir(CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<TransferenciaInternaRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new CrearTransferenciaInternaCommand(
            body.LoteId, body.AlmacenOrigenId, body.AlmacenDestinoId, body.Cantidad,
            body.ReferenciaUnica ?? string.Empty, body.PersonalUuid), cancellationToken);
        return result.EsRepetida
            ? Ok(ContratoHelper.Envolver("transferencia", result))
            : StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("transferencia", result));
    }

    /// <summary>CDU-31: registra consumo de carro o botiquín y genera la reposición desde Farmacia Central.</summary>
    [HttpPost("consumos-carro")]
    public async Task<IActionResult> RegistrarConsumo(CancellationToken cancellationToken)
    {
        var body = await ContratoRequestReader.LeerAtributosAsync<ConsumoCarroRequest>(Request, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(new RegistrarConsumoCarroCommand(
            body.AlmacenDestinoId, body.ReferenciaConsumo ?? string.Empty, body.PersonalUuid, body.Partidas ?? []), cancellationToken);
        return result.EsRepetida
            ? Ok(ContratoHelper.Envolver("reposicion", result))
            : StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("reposicion", result));
    }

    [HttpGet("alertas-caducidad")]
    public async Task<IActionResult> ConsultarCaducidades([FromQuery] int dias = 30, CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new ConsultarCaducidadSubalmacenesQuery(dias), cancellationToken);
        return Ok(ContratoHelper.Envolver("alertasCaducidad", result));
    }
}
