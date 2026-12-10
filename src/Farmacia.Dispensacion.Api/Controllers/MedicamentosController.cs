using Farmacia.Dispensacion.Application.Common.Models;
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
}
