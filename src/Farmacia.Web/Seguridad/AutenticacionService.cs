using System.Security.Claims;
using System.Text.Json;
using Farmacia.Web.Configuracion;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Farmacia.Web.Seguridad;

public sealed class OpcionesAutenticacion
{
    public const string Seccion = "Autenticacion";

    public List<UsuarioWeb> Usuarios { get; set; } = [];
}

public enum EstadoLogin
{
    Exitoso,
    CredencialesInvalidas,
    ServicioNoDisponible,
    SsoHabilitado
}

/// <summary>Nombres de los claims que guarda la cookie de sesión.</summary>
public static class ClaimsFarmacia
{
    public const string Usuario = "usuario";
    public const string PersonalUuid = "personalUuid";
    public const string TokenApi = "tokenApi";
}

/// <summary>
/// Abre una sesión de demo con cuentas locales cuando el SSO está apagado. Si OIDC está activo,
/// rechaza este flujo y la Web autentica contra Seguridad Informática.
///
/// </summary>
public sealed class AutenticacionService(
    HttpClient http,
    IOptionsMonitor<OpcionesAutenticacion> autenticacion,
    IOptions<OpcionesApi> api,
    IOptionsMonitor<SsoOptions> sso,
    ILogger<AutenticacionService> logger)
{
    // Se usa cuando el usuario no existe, para que la respuesta tarde lo mismo y no revele qué cuentas existen.
    private static readonly string HashDeRelleno = HashContrasena.Generar(Guid.NewGuid().ToString());

    public async Task<EstadoLogin> IniciarSesionAsync(HttpContext contexto, string usuario, string contrasena, CancellationToken cancelacion)
    {
        if (sso.CurrentValue.Habilitado)
        {
            return EstadoLogin.SsoHabilitado;
        }

        var cuenta = autenticacion.CurrentValue.Usuarios
            .FirstOrDefault(u => string.Equals(u.Usuario, usuario.Trim(), StringComparison.OrdinalIgnoreCase));

        var contrasenaValida = HashContrasena.Verificar(contrasena, cuenta?.ContrasenaHash ?? HashDeRelleno);
        if (cuenta is null || !contrasenaValida)
        {
            logger.LogWarning("Inicio de sesión rechazado para {Usuario}", usuario);
            return EstadoLogin.CredencialesInvalidas;
        }

        var token = await PedirTokenAsync(cuenta.Rol, cuenta.PersonalUuid, cancelacion);
        if (token is null)
        {
            return EstadoLogin.ServicioNoDisponible;
        }

        var identidad = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, cuenta.Usuario),
            new Claim(ClaimTypes.Name, string.IsNullOrWhiteSpace(cuenta.Nombre) ? cuenta.Usuario : cuenta.Nombre),
            new Claim(ClaimTypes.Role, cuenta.Rol),
            new Claim(ClaimsFarmacia.Usuario, cuenta.Usuario),
            new Claim(ClaimsFarmacia.PersonalUuid, cuenta.PersonalUuid),
            new Claim(ClaimsFarmacia.TokenApi, token.Value.AccessToken)
        ], CookieAuthenticationDefaults.AuthenticationScheme);

        // La sesión dura lo mismo que el token (menos un minuto de margen).
        var propiedades = new AuthenticationProperties
        {
            IsPersistent = false,
            ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, token.Value.ExpiresIn - 60))
        };

        await contexto.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identidad), propiedades);
        logger.LogInformation("Inicio de sesión de {Usuario} con rol {Rol}", cuenta.Usuario, cuenta.Rol);
        return EstadoLogin.Exitoso;
    }

    public Task CerrarSesionAsync(HttpContext contexto) =>
        contexto.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>
    /// Token de la propia Web, sin usuario: la API le asigna el rol SERVICIO. Lo usa el relevo de eventos en tiempo real.
    /// </summary>
    public Task<(string AccessToken, int ExpiresIn)?> PedirTokenServicioAsync(CancellationToken cancelacion) =>
        PedirTokenAsync(null, null, cancelacion);

    private async Task<(string AccessToken, int ExpiresIn)?> PedirTokenAsync(string? rol, string? personalUuid, CancellationToken cancelacion)
    {
        var opciones = api.Value;
        var campos = new Dictionary<string, string>
        {
            ["client_id"] = opciones.ClientId,
            ["client_secret"] = opciones.ClientSecret
        };
        if (!string.IsNullOrWhiteSpace(rol))
        {
            campos["rol"] = rol;
        }

        if (!string.IsNullOrWhiteSpace(personalUuid))
        {
            campos["personal_uuid"] = personalUuid;
        }

        var formulario = new FormUrlEncodedContent(campos);

        try
        {
            using var respuesta = await http.PostAsync("api/auth/token", formulario, cancelacion);
            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogError("La API rechazó la solicitud de token ({Codigo})", (int)respuesta.StatusCode);
                return null;
            }

            using var json = await JsonDocument.ParseAsync(await respuesta.Content.ReadAsStreamAsync(cancelacion), cancellationToken: cancelacion);
            var atributos = json.RootElement.GetProperty("data").GetProperty("attributes");
            var accessToken = atributos.GetProperty("accessToken").GetString();
            var expira = atributos.TryGetProperty("expiresIn", out var e) && e.TryGetInt32(out var segundos) ? segundos : 3600;
            return string.IsNullOrWhiteSpace(accessToken) ? null : (accessToken, expira);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogError(ex, "No se pudo obtener el token de la API de Farmacia");
            return null;
        }
    }
}
