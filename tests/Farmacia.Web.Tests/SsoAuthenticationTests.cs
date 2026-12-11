using System.Security.Claims;
using Farmacia.Web.Seguridad;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;

namespace Farmacia.Web.Tests;

public sealed class SsoAuthenticationTests
{
    [Fact]
    public void SsoEstaApagadoPorDefecto()
    {
        Assert.False(new SsoOptions().Habilitado);
    }

    [Fact]
    public void ProyectaSoloRolesDeFarmaciaDesdeElTokenValidado()
    {
        var token = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", "seg-usuario-prueba"),
            new Claim("preferred_username", "farmaceutico.prueba"),
            new Claim("personalUuid", "personal-prueba"),
            new Claim("modulo", "FAR"),
            new Claim("modulo", "EXP"),
            new Claim("rol", "FAR_AUXILIAR_FARMACIA"),
            new Claim("rol", "EXP_MEDICO")
        ], "Bearer"));

        var identidad = SsoClaimsMapper.CrearIdentidadDesdeTokenValidado(token, "access-token-prueba");

        Assert.Equal("farmaceutico.prueba", identidad.Name);
        Assert.Equal("personal-prueba", identidad.FindFirst(ClaimsFarmacia.PersonalUuid)?.Value);
        Assert.Equal("access-token-prueba", identidad.FindFirst(ClaimsFarmacia.TokenApi)?.Value);
        Assert.Equal(["FAR_AUXILIAR"], identidad.FindAll(ClaimTypes.Role).Select(claim => claim.Value));
    }

    [Fact]
    public void RechazaTokenSinAccesoAFarmacia()
    {
        var token = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", "seg-usuario-prueba"),
            new Claim("preferred_username", "medico.prueba"),
            new Claim("personalUuid", "personal-prueba"),
            new Claim("modulo", "EXP"),
            new Claim("rol", "EXP_MEDICO")
        ], "Bearer"));

        Assert.Throws<SecurityTokenValidationException>(() =>
            SsoClaimsMapper.CrearIdentidadDesdeTokenValidado(token, "token-de-otro-modulo"));
    }

    [Fact]
    public async Task ElTicketSeGuardaEnServidorTrasUnaClaveOpacaYSePuedeEliminar()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var tienda = new MemoryCacheTicketStore(cache);
        var identidad = new ClaimsIdentity(
            [new Claim(ClaimsFarmacia.TokenApi, "access-token-secreto")],
            "Cookies");
        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(identidad),
            new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(5) },
            "Cookies");

        var clave = await tienda.StoreAsync(ticket);

        Assert.DoesNotContain("access-token-secreto", clave);
        Assert.Equal("access-token-secreto",
            (await tienda.RetrieveAsync(clave))?.Principal.FindFirst(ClaimsFarmacia.TokenApi)?.Value);

        await tienda.RemoveAsync(clave);

        Assert.Null(await tienda.RetrieveAsync(clave));
    }
}
