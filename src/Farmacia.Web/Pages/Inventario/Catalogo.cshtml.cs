using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>CDU-16: consulta del cuadro básico (FAR-1) y de la existencia disponible de una clave (FAR-2).</summary>
[Authorize(Roles = RolesWeb.CatalogoExistencias)]
public sealed class CatalogoModel(FarmaciaApiClient api) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Busqueda { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool SoloAltoRiesgo { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool SoloRedFria { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Clave { get; set; }

    public IReadOnlyList<MedicamentoCatalogo> Medicamentos { get; private set; } = [];

    public Existencia? Existencia { get; private set; }

    public MedicamentoCatalogo? Seleccionado => Medicamentos.FirstOrDefault(m => m.ClaveMedicamento == Clave);

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        var catalogo = await api.GetAsync<List<MedicamentoCatalogo>>(FarmaciaApiClient.Ruta("api/medicamentos",
            ("busqueda", Busqueda),
            ("soloAltoRiesgo", SoloAltoRiesgo ? "true" : null),
            ("soloRedFria", SoloRedFria ? "true" : null)), cancelacion);
        if (Correcto(catalogo))
        {
            Medicamentos = (catalogo.Datos ?? []).OrderBy(m => m.DenominacionGenerica).ToList();
        }

        if (!string.IsNullOrWhiteSpace(Clave))
        {
            var existencia = await api.GetAsync<Existencia>(FarmaciaApiClient.Ruta("api/existencias", ("claveMedicamento", Clave)), cancelacion);
            if (Correcto(existencia))
            {
                Existencia = existencia.Datos;
            }
        }
    }

    /// <summary>Ruta a esta misma consulta con otra clave seleccionada, conservando los filtros.</summary>
    public string RutaCon(string clave) => FarmaciaApiClient.Ruta("/Inventario/Catalogo",
        ("busqueda", Busqueda), ("soloAltoRiesgo", SoloAltoRiesgo ? "true" : null), ("soloRedFria", SoloRedFria ? "true" : null), ("clave", clave));
}
