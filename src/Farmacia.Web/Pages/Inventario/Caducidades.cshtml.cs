using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>CDU-19: lotes por color según los días que les faltan para caducar.</summary>
[Authorize(Roles = RolesWeb.Caducidades)]
public sealed class CaducidadesModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Color { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Clave { get; set; }

    public IReadOnlyList<LoteSemaforo> Lotes { get; private set; } = [];

    /// <summary>Cuántos lotes hay de cada color, en el orden del semáforo.</summary>
    public IReadOnlyList<(string Color, int Lotes)> Resumen { get; private set; } = [];

    public List<SelectListItem> Colores { get; } = CatalogoService.Opciones(typeof(ColorSemaforo));

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        var resultado = await api.GetAsync<List<LoteSemaforo>>(
            FarmaciaApiClient.Ruta("api/caducidades/semaforo", ("color", Color), ("claveMedicamento", Clave)), cancelacion);
        if (!Correcto(resultado))
        {
            return;
        }

        Lotes = (resultado.Datos ?? []).OrderBy(l => l.DiasParaCaducar).ToList();
        Resumen = Colores.Select(c => (c.Value, Lotes.Count(l => l.Color == c.Value))).ToList();
    }
}
