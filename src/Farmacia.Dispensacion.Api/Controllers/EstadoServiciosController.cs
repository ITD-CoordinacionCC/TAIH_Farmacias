using Farmacia.Dispensacion.Api.Salud;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

/// <summary>
/// Disponibilidad de los servicios de los que depende Farmacia: sus dos bases de datos y los módulos del hospital.
/// Solo existe en la API interna (la usa la web); la API externa no la publica.
/// </summary>
[ApiController]
[Route("api/estado-servicios")]
[Authorize(Roles = $"{RolesFarmacia.Auxiliar},{RolesFarmacia.Farmaceutico},{RolesFarmacia.ResponsableSanitario},{RolesFarmacia.Supervisor}")]
public sealed class EstadoServiciosController(MonitorServicios monitor) : ControllerBase
{
    /// <summary>Última revisión de cada servicio. Con <c>actualizar=true</c> revisa en ese momento.</summary>
    [HttpGet]
    public async Task<IActionResult> Consultar([FromQuery] bool actualizar, CancellationToken cancellationToken)
    {
        var servicios = await monitor.ObtenerAsync(actualizar, cancellationToken);
        return Ok(ContratoHelper.Envolver("estadoServicios", servicios));
    }
}
