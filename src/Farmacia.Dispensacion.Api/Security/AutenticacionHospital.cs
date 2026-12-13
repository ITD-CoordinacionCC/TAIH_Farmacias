using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Farmacia.Dispensacion.Api.Security;

/// <summary>
/// Acepta los dos tipos de token que circulan en el hospital: HS256 con la llave común (contrato v0.2) y RS256
/// emitido por Seguridad Informática, este último solo cuando Modulos:Seguridad:Modo es Http.
/// </summary>
public static class AutenticacionHospital
{
    private const string EsquemaPorDefecto = "Hospital";
    private const string EsquemaSeguridad = "Seguridad";
    private const string ClaimRol = "rol";
    private const string PrefijoBearer = "Bearer ";
    private const string ParametroTokenHubs = "access_token";
    private const string PrefijoHubs = "/hubs";

    public static IServiceCollection AddAutenticacionHospital(this IServiceCollection services)
    {
        services.AddAuthentication(EsquemaPorDefecto)
            .AddPolicyScheme(EsquemaPorDefecto, null, options => options.ForwardDefaultSelector = ElegirEsquema)
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(EsquemaSeguridad);

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOpciones) =>
            {
                var jwt = jwtOpciones.Value;
                var parametros = CrearParametros(jwt);
                parametros.ValidateIssuerSigningKey = true;
                parametros.IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.ObtenerLlaveEfectiva()));
                parametros.ClockSkew = TimeSpan.FromMinutes(1);

                options.MapInboundClaims = false;
                options.TokenValidationParameters = parametros;
                options.Events = CrearEventos();
            });

        // Las llaves públicas se descargan del JWKS de Seguridad y quedan en caché; no hay secreto que repartir.
        services.AddOptions<JwtBearerOptions>(EsquemaSeguridad)
            .Configure<IOptions<ModulosOptions>, IOptions<JwtOptions>, IHostEnvironment, IConfiguration>(
                (options, modulos, jwtOpciones, ambiente, configuracion) =>
                {
                    var parametros = CrearParametros(jwtOpciones.Value);
                    parametros.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
                    parametros.ClockSkew = TimeSpan.FromSeconds(30);

                    options.Authority = modulos.Value.Seguridad.UrlBase.TrimEnd('/');
                    options.RequireHttpsMetadata = !ambiente.IsDevelopment();
                    options.BackchannelTimeout = TimeSpan.FromSeconds(
                        Math.Clamp(configuracion.GetValue<int?>("SegundosEspera") ?? 5, 1, 30));
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters = parametros;
                    options.Events = CrearEventos();
                });

        return services;
    }

    private static string ElegirEsquema(HttpContext context)
    {
        var seguridad = context.RequestServices.GetRequiredService<IOptions<ModulosOptions>>().Value.Seguridad;
        var encabezado = context.Request.Headers.Authorization.ToString();
        var token = encabezado.StartsWith(PrefijoBearer, StringComparison.OrdinalIgnoreCase)
            ? encabezado[PrefijoBearer.Length..].Trim()
            : TokenDeHub(context.Request);

        return string.Equals(seguridad.Modo, "Http", StringComparison.OrdinalIgnoreCase)
               && !string.IsNullOrEmpty(token)
               && EsRs256(token)
            ? EsquemaSeguridad
            : JwtBearerDefaults.AuthenticationScheme;
    }

    /// <summary>
    /// Los clientes de navegador no pueden mandar encabezados al abrir un WebSocket; SignalR manda el token en el query.
    /// Solo se acepta así en las rutas de los hubs, para que no termine en los logs de las demás rutas.
    /// </summary>
    private static string? TokenDeHub(HttpRequest request) =>
        request.Path.StartsWithSegments(PrefijoHubs) && request.Query.TryGetValue(ParametroTokenHubs, out var valor)
            ? valor.ToString()
            : null;

    private static bool EsRs256(string token)
    {
        var lector = new JsonWebTokenHandler();
        try
        {
            return lector.CanReadToken(token) && lector.ReadJsonWebToken(token).Alg == SecurityAlgorithms.RsaSha256;
        }
        catch (Exception ex) when (ex is ArgumentException or SecurityTokenException or JsonException)
        {
            return false;
        }
    }

    private static TokenValidationParameters CrearParametros(JwtOptions jwt) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = jwt.Emisor,
        ValidateAudience = true,
        ValidAudience = jwt.Audiencia,
        ValidateLifetime = true,
        RoleClaimType = ClaimRol,
        NameClaimType = "sub"
    };

    private static JwtBearerEvents CrearEventos() => new()
    {
        OnMessageReceived = context =>
        {
            if (string.IsNullOrEmpty(context.Token) && TokenDeHub(context.Request) is { Length: > 0 } token)
            {
                context.Token = token;
            }

            return Task.CompletedTask;
        },
        OnTokenValidated = context =>
        {
            AgregarRolesEquivalentes(context.Principal);
            return Task.CompletedTask;
        },
        OnChallenge = async context =>
        {
            context.HandleResponse();
            await EscribirErrorAsync(context.Response, StatusCodes.Status401Unauthorized, "NO_AUTENTICADO",
                "Unauthorized", "Token JWT ausente, expirado o inválido.");
        },
        OnForbidden = context => EscribirErrorAsync(context.Response, StatusCodes.Status403Forbidden, "ROL_SIN_PERMISO",
            "Forbidden", "El rol del token no tiene autorización para este recurso.")
    };

    // Seguridad dio de alta dos roles de Farmacia con otro nombre; valen lo mismo que los propios.
    private static void AgregarRolesEquivalentes(ClaimsPrincipal? principal)
    {
        if (principal?.Identity is not ClaimsIdentity identidad)
        {
            return;
        }

        (string DeSeguridad, string Propio)[] equivalencias =
        [
            (RolesFarmacia.AuxiliarEnSeguridad, RolesFarmacia.Auxiliar),
            (RolesFarmacia.SupervisorEnSeguridad, RolesFarmacia.Supervisor)
        ];

        foreach (var (deSeguridad, propio) in equivalencias)
        {
            if (identidad.HasClaim(ClaimRol, deSeguridad) && !identidad.HasClaim(ClaimRol, propio))
            {
                identidad.AddClaim(new Claim(ClaimRol, propio));
            }
        }
    }

    private static async Task EscribirErrorAsync(HttpResponse response, int estado, string codigo, string titulo, string detalle)
    {
        response.StatusCode = estado;
        response.ContentType = "application/json; charset=utf-8";
        var error = new ContratoErrorResponse([new ContratoErrorItem(codigo, titulo, detalle, estado)]);
        await response.WriteAsync(JsonSerializer.Serialize(error, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
