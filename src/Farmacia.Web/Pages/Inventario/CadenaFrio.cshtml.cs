using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>CDU-17: lecturas de temperatura de la red fría; una lectura fuera de 2-8 °C marca excursión térmica.</summary>
[Authorize(Roles = RolesWeb.CadenaFrio)]
public sealed class CadenaFrioModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public FiltroLecturas Filtro { get; set; } = new();

    [BindProperty]
    public FormularioLecturaFrio Formulario { get; set; } = new();

    public LecturaFrio? Registrada { get; private set; }

    public IReadOnlyList<LecturaFrio> Lecturas { get; private set; } = [];

    public List<SelectListItem> Almacenes { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (FormularioValido(nameof(Formulario)))
        {
            var f = Formulario;
            var resultado = await api.PostAsync<LecturaFrio>("api/cadena-frio/lecturas", "lecturaCadenaFrio", new
            {
                almacen = f.Almacen,
                origenSensor = f.OrigenSensor,
                temperatura = f.Temperatura,
                humedad = f.Humedad,
                personalUuid = PersonalUuid,
                observaciones = f.Observaciones
            }, cancelacion);

            if (Correcto(resultado))
            {
                Registrada = resultado.Datos;
                Formulario = new FormularioLecturaFrio { Almacen = f.Almacen, OrigenSensor = f.OrigenSensor };
                ModelState.Clear();
            }
        }

        await CargarAsync(cancelacion);
        return Page();
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Almacenes = catalogo.OpcionesAlmacenes();
        var resultado = await api.GetAsync<List<LecturaFrio>>(Filtro.Ruta("api/cadena-frio/lecturas"), cancelacion);
        if (Correcto(resultado))
        {
            Lecturas = resultado.Datos ?? [];
        }
    }
}

/// <summary>Filtros de las lecturas de cadena de frío y de condiciones ambientales.</summary>
public sealed class FiltroLecturas
{
    public string? Almacen { get; set; }
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    public bool SoloAlertas { get; set; }

    /// <summary>Ruta con los filtros. "Hasta" incluye todo ese día, porque la API compara la hora exacta.</summary>
    public string Ruta(string ruta) => FarmaciaApiClient.Ruta(ruta,
        ("almacen", Almacen),
        ("desde", Desde?.ToString("yyyy-MM-dd")),
        ("hasta", Hasta?.ToString("yyyy-MM-dd") is { } dia ? $"{dia}T23:59:59" : null),
        ("soloAlertas", SoloAlertas ? "true" : null));
}

public sealed class FormularioLecturaFrio
{
    [Required(ErrorMessage = "Elige el almacén.")]
    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [StringLength(60)]
    [Display(Name = "Sensor o refrigerador")]
    public string? OrigenSensor { get; set; }

    [Required(ErrorMessage = "Escribe la temperatura.")]
    [Range(-40, 60, ErrorMessage = "La temperatura debe estar entre -40 y 60 °C.")]
    [Display(Name = "Temperatura (°C)")]
    public decimal? Temperatura { get; set; }

    [Range(0, 100, ErrorMessage = "La humedad va de 0 a 100 %.")]
    [Display(Name = "Humedad (%)")]
    public decimal? Humedad { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
