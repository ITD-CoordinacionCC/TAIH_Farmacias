using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Seguridad;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Farmacia.Web.Pages;

[AllowAnonymous]
public sealed class LoginModel(AutenticacionService autenticacion, Microsoft.Extensions.Options.IOptions<SsoOptions> sso) : PageModel
{
    [BindProperty]
    [Required(ErrorMessage = "Escribe tu usuario.")]
    [StringLength(60)]
    [Display(Name = "Usuario")]
    public string Usuario { get; set; } = string.Empty;

    [BindProperty]
    [Required(ErrorMessage = "Escribe tu contraseña.")]
    [StringLength(128)]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña")]
    public string Contrasena { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool Expirada { get; set; }

    public string? Error { get; private set; }

    public bool SsoHabilitado => sso.Value.Habilitado;

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true && !Expirada)
        {
            return RedirectToPage("/Index");
        }

        if (SsoHabilitado)
        {
            return IniciarSso();
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (SsoHabilitado)
        {
            return IniciarSso();
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var estado = await autenticacion.IniciarSesionAsync(HttpContext, Usuario, Contrasena, cancelacion);
        if (estado != EstadoLogin.Exitoso)
        {
            Error = estado == EstadoLogin.CredencialesInvalidas
                ? "El usuario o la contraseña no son válidos."
                : "No se pudo iniciar sesión porque la API de Farmacia no responde. Intenta de nuevo en unos minutos.";
            Contrasena = string.Empty;
            return Page();
        }

        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : "/");
    }

    public async Task<IActionResult> OnPostSalirAsync()
    {
        if (SsoHabilitado)
        {
            var sesion = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            var propiedades = new AuthenticationProperties { RedirectUri = "/Login" };
            var idToken = sesion.Properties?.GetTokenValue("id_token");
            if (!string.IsNullOrWhiteSpace(idToken))
            {
                propiedades.StoreTokens([new AuthenticationToken { Name = "id_token", Value = idToken }]);
            }

            return new SignOutResult(
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme],
                propiedades);
        }

        await autenticacion.CerrarSesionAsync(HttpContext);
        return RedirectToPage("/Login");
    }

    private IActionResult IniciarSso()
    {
        var destino = Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/";
        return Challenge(new AuthenticationProperties { RedirectUri = destino }, OpenIdConnectDefaults.AuthenticationScheme);
    }
}
