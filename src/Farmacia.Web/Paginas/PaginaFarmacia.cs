using System.Security.Claims;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Farmacia.Web.Paginas;

/// <summary>Base de las pantallas: datos del usuario y mensajes de error o de éxito.</summary>
public abstract class PaginaFarmacia : PageModel
{
    /// <summary>Errores de la última operación, tal como los explicó la API.</summary>
    public List<string> Errores { get; } = [];

    /// <summary>Mensaje de éxito que sobrevive a una redirección.</summary>
    [TempData]
    public string? Exito { get; set; }

    protected string PersonalUuid => User.FindFirstValue(ClaimsFarmacia.PersonalUuid) ?? string.Empty;

    public bool PuedeHacer(string roles) => RolesWeb.Tiene(User, roles);

    /// <summary>Copia los errores del resultado a la página y dice si la llamada salió bien.</summary>
    protected bool Correcto<T>(ResultadoApi<T> resultado)
    {
        if (!resultado.Exito)
        {
            Errores.AddRange(resultado.Errores);
        }

        return resultado.Exito;
    }

    /// <summary>Agrega a la lista de errores los del formulario (campos obligatorios, rangos, formatos).</summary>
    protected bool FormularioValido()
    {
        if (ModelState.IsValid)
        {
            return true;
        }

        Errores.AddRange(ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Where(m => m.Length > 0).Distinct());
        return false;
    }

    /// <summary>
    /// Igual que <see cref="FormularioValido()"/>, pero solo con los campos del formulario que se envió
    /// (útil cuando la página tiene varios formularios).
    /// </summary>
    protected bool FormularioValido(string prefijo)
    {
        var ajenas = ModelState.Keys
            .Where(k => k.Length > 0 && k != prefijo
                        && !k.StartsWith(prefijo + ".", StringComparison.Ordinal)
                        && !k.StartsWith(prefijo + "[", StringComparison.Ordinal))
            .ToList();
        foreach (var clave in ajenas)
        {
            ModelState.Remove(clave);
        }

        return FormularioValido();
    }
}

/// <summary>
/// Si la API responde 401 (el token venció), cierra la sesión y manda al login con la página de regreso.
/// </summary>
public sealed class SesionExpiradaFilter(AutenticacionService autenticacion) : IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var ejecutado = await next();
        if (ejecutado.Exception is not SesionExpiradaException)
        {
            return;
        }

        ejecutado.ExceptionHandled = true;
        await autenticacion.CerrarSesionAsync(context.HttpContext);
        var solicitud = context.HttpContext.Request;
        ejecutado.Result = new RedirectToPageResult("/Login", new { ReturnUrl = $"{solicitud.Path}{solicitud.QueryString}", expirada = true });
    }
}
