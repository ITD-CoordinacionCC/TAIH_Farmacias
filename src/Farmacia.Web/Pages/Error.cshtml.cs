using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Farmacia.Web.Pages;

/// <summary>
/// Errores de la interfaz. También muestra los 404: una ruta que no existe o una pantalla que el rol no puede usar
/// (para ese rol, la pantalla no existe). Sin handlers: así responde igual si la petición original era un POST.
/// </summary>
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
[AllowAnonymous]
public sealed class ErrorModel : PageModel
{
    public string RequestId => Activity.Current?.Id ?? HttpContext.TraceIdentifier;

    public bool ShowRequestId => !NoEncontrada && !string.IsNullOrEmpty(RequestId);

    /// <summary>La página no existe, o no existe para el rol de la sesión.</summary>
    public bool NoEncontrada => Request.Query["codigo"] == "404";
}
