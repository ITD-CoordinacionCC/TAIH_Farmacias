using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Farmacia.Web.Pages.Demo;

/// <summary>
/// Últimos folios que regresó la API, para que los ejemplos de demostración llenen solos los campos de folio.
/// Solo responde con Demo:Ejemplos=true.
/// </summary>
public sealed class FoliosModel(FarmaciaApiClient api, IConfiguration configuracion) : PageModel
{
    public async Task<IActionResult> OnGetAsync(CancellationToken cancelacion)
    {
        if (!configuracion.GetValue<bool>("Demo:Ejemplos"))
        {
            return NotFound();
        }

        var resultado = await api.GetAsync<Dictionary<string, string>>("api/demo/ultimos-folios", cancelacion);
        return new JsonResult(resultado.Exito ? resultado.Datos ?? [] : new Dictionary<string, string>());
    }
}
