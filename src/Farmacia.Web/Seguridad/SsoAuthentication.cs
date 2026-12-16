using System.Security.Claims;
using System.Security.Cryptography;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Farmacia.Web.Seguridad;

/// <summary>Configuración del inicio de sesión OIDC contra Seguridad Informática.</summary>
public sealed class SsoOptions
{
    public const string SectionName = "Seguridad:Sso";

    public bool Habilitado { get; set; }
    public string Authority { get; set; } = "http://localhost:5089";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string Emisor { get; set; } = "hospital-seguridad";
    public string Audiencia { get; set; } = "hospital-api";
}

/// <summary>
/// Configura el esquema local o SSO. Cuando OIDC está activo, el navegador recibe un identificador de sesión opaco;
/// el ticket y sus tokens quedan en la caché del servidor.
/// </summary>
public static class SsoAuthentication
{
    public static IServiceCollection AddFarmaciaAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.Configure<SsoOptions>(configuration.GetSection(SsoOptions.SectionName));
        var sso = configuration.GetSection(SsoOptions.SectionName).Get<SsoOptions>() ?? new SsoOptions();
        if (sso.Habilitado &&
            (string.IsNullOrWhiteSpace(sso.Authority) ||
             string.IsNullOrWhiteSpace(sso.ClientId) ||
             string.IsNullOrWhiteSpace(sso.ClientSecret)))
        {
            throw new InvalidOperationException(
                "El SSO está habilitado, pero falta Seguridad:Sso:Authority, ClientId o ClientSecret.");
        }

        services.AddSingleton<ITicketStore, MemoryCacheTicketStore>();
        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<ITicketStore>((options, store) => options.SessionStore = store);

        var autenticacion = services.AddAuthentication(options =>
        {
            options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultSignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = sso.Habilitado
                ? OpenIdConnectDefaults.AuthenticationScheme
                : CookieAuthenticationDefaults.AuthenticationScheme;
        });

        autenticacion.AddCookie(options =>
        {
            options.LoginPath = "/Login";
            // Lo que el rol no puede usar no existe para él: responde 404, igual que una ruta inexistente,
            // en lugar de mandar a un aviso de "no tienes acceso".
            options.Events.OnRedirectToAccessDenied = contexto =>
            {
                contexto.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            };
            options.Cookie.Name = ".Farmacia.Sesion";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(1);
            options.SlidingExpiration = false;
        });

        if (sso.Habilitado)
        {
            autenticacion.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
            {
                options.Authority = sso.Authority.TrimEnd('/');
                options.RequireHttpsMetadata = !environment.IsDevelopment();
                options.ClientId = sso.ClientId;
                options.ClientSecret = sso.ClientSecret;
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.ResponseMode = "query";
                options.UsePkce = true;
                options.CallbackPath = "/signin-oidc";
                options.SignedOutCallbackPath = "/signout-callback-oidc";
                options.SignedOutRedirectUri = "/Login";
                options.SaveTokens = true;
                options.MapInboundClaims = false;
                options.GetClaimsFromUserInfoEndpoint = false;
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.TokenValidationParameters.ValidIssuer = sso.Emisor;
                options.TokenValidationParameters.ValidAlgorithms = ["RS256"];
                options.TokenValidationParameters.NameClaimType = "preferred_username";
                options.TokenValidationParameters.RoleClaimType = ClaimTypes.Role;

                options.Events.OnTokenValidated = async context =>
                {
                    var accessToken = context.TokenEndpointResponse?.AccessToken;
                    if (string.IsNullOrWhiteSpace(accessToken))
                    {
                        context.Fail("Seguridad no entregó un token de acceso.");
                        return;
                    }

                    try
                    {
                        var configurationManager = context.Options.ConfigurationManager;
                        if (configurationManager is null)
                        {
                            context.Fail("No se pudo cargar la configuración OIDC de Seguridad.");
                            return;
                        }

                        var oidcConfiguration = await configurationManager.GetConfigurationAsync(
                            context.HttpContext.RequestAborted);
                        var validation = new TokenValidationParameters
                        {
                            ValidateIssuer = true,
                            ValidIssuer = sso.Emisor,
                            ValidateAudience = true,
                            ValidAudience = sso.Audiencia,
                            ValidateIssuerSigningKey = true,
                            IssuerSigningKeys = oidcConfiguration.SigningKeys,
                            RequireSignedTokens = true,
                            ValidateLifetime = true,
                            ValidAlgorithms = ["RS256"],
                            NameClaimType = "preferred_username",
                            RoleClaimType = "rol",
                            ClockSkew = TimeSpan.FromSeconds(30)
                        };
                        var tokenHandler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler { MapInboundClaims = false };
                        var principal = tokenHandler.ValidateToken(accessToken, validation, out _);
                        var identidadFarmacia = SsoClaimsMapper.CrearIdentidadDesdeTokenValidado(principal, accessToken);
                        context.Principal?.AddIdentity(identidadFarmacia);
                    }
                    catch (Exception ex) when (ex is SecurityTokenException or InvalidOperationException or HttpRequestException or IOException)
                    {
                        context.Fail("El token de acceso de Seguridad no es válido para Farmacia.");
                    }
                };
            });
        }

        return services;
    }
}

/// <summary>Convierte solo roles FAR del access token ya validado al esquema que consume la Web.</summary>
public static class SsoClaimsMapper
{
    public static ClaimsIdentity CrearIdentidadDesdeTokenValidado(ClaimsPrincipal tokenValidado, string accessToken)
    {
        if (!tokenValidado.Claims.Any(claim => claim.Type == "modulo" && claim.Value == "FAR"))
        {
            throw new SecurityTokenValidationException("El token de Seguridad no incluye acceso al módulo FAR.");
        }

        var usuario = tokenValidado.FindFirst("preferred_username")?.Value;
        var sub = tokenValidado.FindFirst("sub")?.Value;
        var personalUuid = tokenValidado.FindFirst("personalUuid")?.Value;
        var roles = tokenValidado.FindAll("rol")
            .Select(claim => NormalizarRol(claim.Value))
            .Where(rol => rol is not null)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(sub) ||
            string.IsNullOrWhiteSpace(personalUuid) || roles.Length == 0)
        {
            throw new SecurityTokenValidationException(
                "El token de Seguridad no incluye usuario, personalUuid o roles FAR válidos.");
        }

        var identidad = new ClaimsIdentity("Farmacia.Sso", ClaimTypes.Name, ClaimTypes.Role);
        identidad.AddClaim(new Claim(ClaimTypes.NameIdentifier, sub));
        identidad.AddClaim(new Claim(ClaimTypes.Name, usuario));
        identidad.AddClaim(new Claim(ClaimsFarmacia.Usuario, usuario));
        identidad.AddClaim(new Claim(ClaimsFarmacia.PersonalUuid, personalUuid));
        identidad.AddClaim(new Claim(ClaimsFarmacia.TokenApi, accessToken));
        foreach (var rol in roles)
        {
            identidad.AddClaim(new Claim(ClaimTypes.Role, rol!));
        }

        return identidad;
    }

    public static string? NormalizarRol(string rol) => rol switch
    {
        "FAR_AUXILIAR_FARMACIA" or "FAR_AUXILIAR" => RolesFarmacia.Auxiliar,
        "FAR_FARMACEUTICO" => RolesFarmacia.Farmaceutico,
        "FAR_RESPONSABLE_SANITARIO" => RolesFarmacia.ResponsableSanitario,
        "FAR_SUPERVISOR_FARMACIA" or "FAR_SUPERVISOR" => RolesFarmacia.Supervisor,
        _ => null
    };
}

/// <summary>Guarda el ticket de autenticación en memoria del servidor y entrega al navegador solo una clave aleatoria.</summary>
public sealed class MemoryCacheTicketStore(IMemoryCache cache) : ITicketStore
{
    private const string Prefijo = "farmacia:sesion:";

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Guardar(key, ticket);
        return Task.FromResult(key);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        Guardar(key, ticket);
        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        cache.TryGetValue(Prefijo + key, out AuthenticationTicket? ticket);
        return Task.FromResult(ticket);
    }

    public Task RemoveAsync(string key)
    {
        cache.Remove(Prefijo + key);
        return Task.CompletedTask;
    }

    private void Guardar(string key, AuthenticationTicket ticket)
    {
        var vence = ticket.Properties.ExpiresUtc ?? DateTimeOffset.UtcNow.AddHours(1);
        cache.Set(Prefijo + key, ticket, new MemoryCacheEntryOptions { AbsoluteExpiration = vence });
    }
}
