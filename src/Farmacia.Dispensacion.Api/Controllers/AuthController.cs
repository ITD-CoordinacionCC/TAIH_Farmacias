using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

/// <summary>
/// Emisión local de tokens JWT compatible con Sección 4 de CONTRATO-HOSPITAL.md.
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly ITokenService _tokenService;

    public AuthController(ITokenService tokenService)
    {
        _tokenService = tokenService;
    }

    [AllowAnonymous]
    [HttpPost("token")]
    [Consumes("application/x-www-form-urlencoded")]
    public IActionResult GenerarToken(
        [FromForm(Name = "client_id")] string? clientId,
        [FromForm(Name = "client_secret")] string? clientSecret,
        [FromForm(Name = "rol")] string? rol,
        [FromForm(Name = "personal_uuid")] string? personalUuid)
    {
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            var err = new ContratoErrorResponse([
                new ContratoErrorItem("CREDENCIALES_INVALIDAS", "Unauthorized",
                    "Debe proporcionar client_id y client_secret.", StatusCodes.Status401Unauthorized)
            ]);
            return Unauthorized(err);
        }

        var rolEfectivo = string.IsNullOrWhiteSpace(rol) ? RolesFarmacia.Servicio : rol.Trim();
        var modulo = clientId.Trim().ToLowerInvariant() == "farmacia" ? "FAR" : "EXT";
        var (token, expiresIn) = _tokenService.GenerarToken(clientId.Trim(), modulo, rolEfectivo, personalUuid);

        return Ok(ContratoHelper.Envolver("token", new
        {
            accessToken = token,
            tokenType = "Bearer",
            expiresIn
        }));
    }
}
