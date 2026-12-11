using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Application.Features.Medicamentos.Queries.ListarMedicamentos;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

[ApiController]
[Route("api/medicamentos")]
[Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class MedicamentosController : ControllerBase
{
    private readonly ISender _sender;

    public MedicamentosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// FAR-1: Catálogo institucional oficial de medicamentos propiedad de Farmacia (Réplica Read-Only).
    /// Acepta filtros ?claveMedicamento=, ?busqueda= o ?q=.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Listar(
        [FromQuery] string? claveMedicamento,
        [FromQuery] string? busqueda,
        [FromQuery(Name = "q")] string? queryAlternativa,
        [FromQuery] bool? soloAltoRiesgo,
        [FromQuery] bool? soloRedFria,
        CancellationToken cancellationToken)
    {
        var term = string.IsNullOrWhiteSpace(busqueda) ? queryAlternativa : busqueda;
        var items = await _sender.Send(
            new ListarMedicamentosQuery(claveMedicamento, term, soloAltoRiesgo, soloRedFria),
            cancellationToken);

        return Ok(ContratoHelper.Envolver("medicamentos", items));
    }

    /// <summary>CDU-28: alta de una clave institucional; los consumidores consultan el catálogo por FAR-1.</summary>
    [HttpPost]
    [Authorize(Roles = $"{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario}")]
    public async Task<IActionResult> Crear([FromBody] ContratoEnvelope<ConfigurarMedicamentoCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new FluentValidation.ValidationException([new FluentValidation.Results.ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = null }, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ContratoHelper.Envolver("medicamento", result));
    }

    [HttpPut("{id:long}")]
    [Authorize(Roles = $"{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario}")]
    public async Task<IActionResult> Actualizar(
        [FromRoute] long id, [FromBody] ContratoEnvelope<ConfigurarMedicamentoCommand> body, CancellationToken cancellationToken)
    {
        if (body?.Data?.Attributes is null)
            throw new FluentValidation.ValidationException([new FluentValidation.Results.ValidationFailure("data.attributes", "El cuerpo data.attributes es obligatorio.")]);
        var result = await _sender.Send(body.Data.Attributes with { Id = id }, cancellationToken);
        return Ok(ContratoHelper.Envolver("medicamento", result));
    }

    /// <summary>Consulta cambios de catálogo para consumidores que implementan el sondeo del contrato.</summary>
    [HttpGet("cambios")]
    [Authorize(Roles = $"{RolesFarmacia.Servicio},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
    public async Task<IActionResult> ConsultarCambios([FromQuery] DateTimeOffset? desde, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConsultarCambiosCatalogoQuery(desde), cancellationToken);
        return Ok(ContratoHelper.Envolver("cambiosCatalogo", result));
    }

    /// <summary>
    /// Uso interno de Farmacia (CDU-28): catálogo con el identificador de cada registro, para editarlo con
    /// <c>PUT /api/medicamentos/{id}</c>. FAR-1 sigue sin exponer identificadores a otros módulos.
    /// </summary>
    [HttpGet("administracion")]
    [Authorize(Roles = $"{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario}")]
    public async Task<IActionResult> ListarAdministracion([FromQuery] string? busqueda, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ListarMedicamentosAdministracionQuery(busqueda), cancellationToken);
        return Ok(ContratoHelper.Envolver("medicamentosAdministracion", result));
    }
}
