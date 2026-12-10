using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Farmacia.Dispensacion.Infrastructure.Security;

/// <summary>
/// Emisor local de JWT HS256 compatible con Seguridad Informática (Sección 4 de CONTRATO-HOSPITAL.md).
/// </summary>
public sealed class JwtTokenService : ITokenService
{
    private readonly JwtOptions _options;

    public JwtTokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    public (string AccessToken, int ExpiresInSeconds) GenerarToken(
        string clientId,
        string modulo,
        string rol,
        string? personalUuid = null,
        IEnumerable<KeyValuePair<string, string>>? claimsAdicionales = null)
    {
        var keyBytes = Encoding.UTF8.GetBytes(_options.ObtenerLlaveEfectiva());
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, clientId),
            new("modulo", modulo),
            new("rol", rol),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (!string.IsNullOrWhiteSpace(personalUuid))
        {
            claims.Add(new Claim("personalUuid", personalUuid));
        }

        // Claims que exige un módulo destino en particular (por ejemplo area_id y permiso en Almacén).
        if (claimsAdicionales is not null)
        {
            claims.AddRange(claimsAdicionales.Select(c => new Claim(c.Key, c.Value)));
        }

        var expires = DateTime.UtcNow.AddMinutes(_options.MinutosVigencia);
        var token = new JwtSecurityToken(
            issuer: _options.Emisor,
            audience: _options.Audiencia,
            claims: claims,
            expires: expires,
            signingCredentials: credentials);

        var serialized = new JwtSecurityTokenHandler().WriteToken(token);
        return (serialized, _options.MinutosVigencia * 60);
    }
}
