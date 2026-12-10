using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Dispensacion.Api.Controllers;

/// <summary>
/// Emisión local de tokens JWT compatible con Sección 4 de CONTRATO-HOSPITAL.md.
/// Acepta x-www-form-urlencoded (oficial) o application/json (adaptable a clientes externos).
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
    public async Task<IActionResult> GenerarToken(CancellationToken cancellationToken)
    {
        string? clientId = null;
        string? clientSecret = null;
        string? rol = null;
        string? personalUuid = null;

        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(cancellationToken);
            clientId = form["client_id"].FirstOrDefault() ?? form["clientId"].FirstOrDefault();
            clientSecret = form["client_secret"].FirstOrDefault() ?? form["clientSecret"].FirstOrDefault();
            rol = form["rol"].FirstOrDefault();
            personalUuid = form["personal_uuid"].FirstOrDefault() ?? form["personalUuid"].FirstOrDefault();
        }
        else if (Request.ContentLength is > 0 || Request.Body.CanRead)
        {
            try
            {
                using var doc = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
                var root = doc.RootElement;
                if (root.TryGetProperty("data", out var dataProp) &&
                    dataProp.TryGetProperty("attributes", out var attrsProp))
                {
                    root = attrsProp;
                }

                clientId = LeerProp(root, "client_id", "clientId");
                clientSecret = LeerProp(root, "client_secret", "clientSecret");
                rol = LeerProp(root, "rol");
                personalUuid = LeerProp(root, "personal_uuid", "personalUuid");
            }
            catch (JsonException)
            {
                return Unauthorized(new ContratoErrorResponse([
                    new ContratoErrorItem("CREDENCIALES_INVALIDAS", "Unauthorized",
                        "Formato de credenciales inválido.", StatusCodes.Status401Unauthorized)
                ]));
            }
        }

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return Unauthorized(new ContratoErrorResponse([
                new ContratoErrorItem("CREDENCIALES_INVALIDAS", "Unauthorized",
                    "Debe proporcionar client_id y client_secret.", StatusCodes.Status401Unauthorized)
            ]));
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

    private static string? LeerProp(JsonElement root, params string[] nombres)
    {
        foreach (var nombre in nombres)
        {
            if (root.TryGetProperty(nombre, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }
        }

        return null;
    }
}
