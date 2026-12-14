using System.Security.Claims;

namespace Farmacia.Dispensacion.Api.Extensions;

/// <summary>Quién hace la operación, según el token de la petición.</summary>
public static class UsuarioToken
{
    /// <summary>
    /// La persona que opera: el claim <c>personalUuid</c> cuando el token lo trae (la Web lo pide con el usuario que
    /// inició sesión) y, si no, el sujeto del token (el módulo que llama o el usuario de Seguridad Informática).
    /// </summary>
    public static string? Actor(this ClaimsPrincipal usuario) =>
        Valor(usuario, "personalUuid") ?? Valor(usuario, "sub") ?? usuario.Identity?.Name;

    private static string? Valor(ClaimsPrincipal usuario, string claim) =>
        usuario.FindFirst(claim)?.Value is { } valor && !string.IsNullOrWhiteSpace(valor) ? valor.Trim() : null;
}
