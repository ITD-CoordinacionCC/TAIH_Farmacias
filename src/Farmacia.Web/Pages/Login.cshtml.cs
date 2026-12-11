using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Farmacia.Web.Pages;

[AllowAnonymous]
public sealed class LoginModel(AutenticacionService autenticacion) : PageModel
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

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true && !Expirada)
        {
            return RedirectToPage("/Index");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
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
        await autenticacion.CerrarSesionAsync(HttpContext);
        return RedirectToPage("/Login");
    }
}
