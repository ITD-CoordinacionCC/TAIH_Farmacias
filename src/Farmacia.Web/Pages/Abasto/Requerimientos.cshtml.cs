using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Abasto;

/// <summary>CDU-21: bitácora de lo que Farmacia debe pedir a Almacén y a los módulos clínicos.</summary>
[Authorize(Roles = RolesWeb.Requerimientos)]
public sealed class RequerimientosModel(FarmaciaApiClient api) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Estado { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Prioridad { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Origen { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Destino { get; set; }

    public IReadOnlyList<Requerimiento> Requerimientos { get; private set; } = [];

    public List<SelectListItem> Estados { get; } = CatalogoService.Opciones(typeof(EstadoRequerimiento));

    public List<SelectListItem> Prioridades { get; } = CatalogoService.Opciones(typeof(PrioridadRequerimiento));

    public List<SelectListItem> Origenes { get; } = CatalogoService.Opciones(typeof(OrigenRequerimiento));

    public List<SelectListItem> Destinos { get; } = DestinoRequerimiento.Valores.Order().Select(d => new SelectListItem(d, d)).ToList();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        var resultado = await api.GetAsync<List<Requerimiento>>(FarmaciaApiClient.Ruta("api/requerimientos",
            ("estado", Estado), ("prioridad", Prioridad), ("origen", Origen), ("moduloDestino", Destino)), cancelacion);
        if (Correcto(resultado))
        {
            Requerimientos = resultado.Datos ?? [];
        }
    }
}
