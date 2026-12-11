using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Farmacia.Dispensacion.UnitTests;

/// <summary>
/// Seguridad Informática en pequeño, como lo describe su guía de integración: publica discovery y JWKS y firma
/// tokens RS256 con una llave generada para la prueba.
/// </summary>
internal sealed class SeguridadFalsa : IAsyncDisposable
{
    private const string Kid = "llave-de-prueba";

    private readonly RSA _rsa = RSA.Create(2048);
    private WebApplication _app = null!;

    public string Url { get; private set; } = string.Empty;

    public static async Task<SeguridadFalsa> IniciarAsync()
    {
        var seguridad = new SeguridadFalsa();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        seguridad._app = builder.Build();

        seguridad._app.MapGet("/.well-known/openid-configuration", () => Results.Json(new Dictionary<string, string>
        {
            ["issuer"] = "hospital-seguridad",
            ["jwks_uri"] = $"{seguridad.Url}/.well-known/jwks.json"
        }));

        seguridad._app.MapGet("/.well-known/jwks.json", () =>
        {
            var publica = seguridad._rsa.ExportParameters(false);
            return Results.Json(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = "RSA", use = "sig", alg = "RS256", kid = Kid,
                        n = Base64UrlEncoder.Encode(publica.Modulus!), e = Base64UrlEncoder.Encode(publica.Exponent!)
                    }
                }
            });
        });

        await seguridad._app.StartAsync();
        seguridad.Url = seguridad._app.Urls.First();
        return seguridad;
    }

    public string FirmarToken(params string[] roles) => Firmar(_rsa, roles);

    /// <summary>Token con la forma correcta pero firmado con una llave que Seguridad no publica.</summary>
    public static string FirmarConOtraLlave(params string[] roles)
    {
        using var otra = RSA.Create(2048);
        return Firmar(otra, roles);
    }

    private static string Firmar(RSA rsa, string[] roles) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = "hospital-seguridad",
        Audience = "hospital-api",
        Expires = DateTime.UtcNow.AddMinutes(10),
        Claims = new Dictionary<string, object>
        {
            ["sub"] = Guid.NewGuid().ToString(),
            ["modulo"] = "FAR",
            // Seguridad manda una cadena si hay un rol y una lista si hay varios.
            ["rol"] = roles.Length == 1 ? roles[0] : roles
        },
        SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = Kid }, SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        }
    });

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _rsa.Dispose();
    }
}
