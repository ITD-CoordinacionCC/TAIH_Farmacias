using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Pages.Sistema;

/// <summary>Disponibilidad de las APIs y bases de datos de Farmacia y de los módulos del hospital de los que depende.</summary>
[Authorize(Roles = RolesWeb.EstadoServicios)]
public sealed class EstadoServiciosModel(EstadoServiciosService estado) : PaginaFarmacia
{
    /// <summary>Revisa en ese momento en lugar de usar la última revisión.</summary>
    [BindProperty(SupportsGet = true)]
    public bool Actualizar { get; set; }

    public PanelServicios Panel { get; private set; } = new([], DateTimeOffset.MinValue);

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        Panel = await estado.ObtenerAsync(Actualizar, cancelacion);
    }
}
