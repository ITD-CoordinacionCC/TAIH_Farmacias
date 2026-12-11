using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.ValidacionClinica;

/// <summary>
/// CDU-25: cuando Almacén no tiene un medicamento, Farmacia sugiere una clave equivalente con existencia. El
/// farmacéutico mantiene las equivalencias y propone la sustitución; el médico la autoriza desde su módulo.
/// </summary>
[Authorize(Roles = RolesWeb.AlternativasTerapeuticas)]
public sealed class AlternativasModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    private const string Ruta = "api/alternativas-terapeuticas";

    [BindProperty(SupportsGet = true)]
    public string? Clave { get; set; }

    [BindProperty(SupportsGet = true)]
    public long? Editar { get; set; }

    [BindProperty]
    public FormularioEquivalencia Equivalencia { get; set; } = new();

    [BindProperty]
    public FormularioPropuesta Propuesta { get; set; } = new();

    public IReadOnlyList<AlternativaDisponible>? Disponibles { get; private set; }

    public IReadOnlyList<AlternativaCatalogo> Equivalencias { get; private set; } = [];

    public PropuestaAlternativa? PropuestaRegistrada { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public IReadOnlyDictionary<string, string> Nombres { get; private set; } = new Dictionary<string, string>();

    public bool PuedeConfigurar => PuedeHacer(RolesWeb.ConfigurarAlternativas);

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarAsync(cancelacion);
        Equivalencia.ClaveOrigen ??= Clave;
        Propuesta.ClaveOrigen ??= Clave;
        if (Editar is { } id && Equivalencias.FirstOrDefault(e => e.Id == id) is { } e)
        {
            Equivalencia = new FormularioEquivalencia
            {
                Id = e.Id, ClaveOrigen = e.ClaveOrigen, ClaveAlternativa = e.ClaveAlternativa, Justificacion = e.Justificacion,
                RequiereAutorizacionMedica = e.RequiereAutorizacionMedica, Activa = e.Activa
            };
        }
    }

    public async Task<IActionResult> OnPostEquivalenciaAsync(CancellationToken cancelacion)
    {
        if (!PuedeConfigurar)
        {
            return Forbid();
        }

        if (!FormularioValido(nameof(Equivalencia)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var e = Equivalencia;
        var cuerpo = new
        {
            claveOrigen = e.ClaveOrigen,
            claveAlternativa = e.ClaveAlternativa,
            justificacion = e.Justificacion,
            requiereAutorizacionMedica = e.RequiereAutorizacionMedica,
            activa = e.Activa
        };
        var resultado = e.Id is { } id
            ? await api.PutAsync<AlternativaCatalogo>($"{Ruta}/catalogo/{id}", "alternativaTerapeutica", cuerpo, cancelacion)
            : await api.PostAsync<AlternativaCatalogo>($"{Ruta}/catalogo", "alternativaTerapeutica", cuerpo, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = e.Id is null ? "Equivalencia agregada." : "Equivalencia actualizada.";
        return RedirectToPage(new { clave = e.ClaveOrigen });
    }

    public async Task<IActionResult> OnPostProponerAsync(CancellationToken cancelacion)
    {
        if (!PuedeConfigurar)
        {
            return Forbid();
        }

        if (FormularioValido(nameof(Propuesta)))
        {
            var resultado = await api.PostAsync<PropuestaAlternativa>($"{Ruta}/propuestas", "propuestaAlternativa", new
            {
                folioReceta = Propuesta.FolioReceta,
                claveOrigen = Propuesta.ClaveOrigen,
                claveAlternativa = Propuesta.ClaveAlternativa,
                solicitadoPor = PersonalUuid
            }, cancelacion);

            if (Correcto(resultado))
            {
                PropuestaRegistrada = resultado.Datos;
            }
        }

        Clave ??= Propuesta.ClaveOrigen;
        await CargarAsync(cancelacion);
        return Page();
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        var medicamentos = await catalogo.MedicamentosAsync(cancelacion);
        Medicamentos = medicamentos.Select(m => new SelectListItem(m.Descripcion, m.ClaveMedicamento)).ToList();
        Nombres = medicamentos.ToDictionary(m => m.ClaveMedicamento, m => m.DenominacionGenerica ?? m.ClaveMedicamento);

        if (!string.IsNullOrWhiteSpace(Clave))
        {
            var disponibles = await api.GetAsync<List<AlternativaDisponible>>(FarmaciaApiClient.Ruta(Ruta, ("claveOrigen", Clave)), cancelacion);
            if (Correcto(disponibles))
            {
                Disponibles = disponibles.Datos ?? [];
            }
        }

        var equivalencias = await api.GetAsync<List<AlternativaCatalogo>>(
            FarmaciaApiClient.Ruta($"{Ruta}/catalogo", ("claveOrigen", Clave)), cancelacion);
        if (Correcto(equivalencias))
        {
            Equivalencias = equivalencias.Datos ?? [];
        }
    }

    public string Nombre(string clave) => Nombres.GetValueOrDefault(clave, clave);
}

public sealed class FormularioEquivalencia
{
    public long? Id { get; set; }

    [Required(ErrorMessage = "Elige el medicamento de origen.")]
    [Display(Name = "Medicamento de origen")]
    public string? ClaveOrigen { get; set; }

    [Required(ErrorMessage = "Elige la alternativa.")]
    [Display(Name = "Alternativa")]
    public string? ClaveAlternativa { get; set; }

    [Required(ErrorMessage = "Escribe la justificación clínica.")]
    [StringLength(500)]
    [Display(Name = "Justificación")]
    public string? Justificacion { get; set; }

    [Display(Name = "Requiere autorización del médico")]
    public bool RequiereAutorizacionMedica { get; set; } = true;

    [Display(Name = "Activa")]
    public bool Activa { get; set; } = true;
}

public sealed class FormularioPropuesta
{
    [Required(ErrorMessage = "Escribe el folio de la receta.")]
    [StringLength(30)]
    [Display(Name = "Folio de receta")]
    public string? FolioReceta { get; set; }

    [Required(ErrorMessage = "Elige el medicamento recetado.")]
    [Display(Name = "Medicamento recetado")]
    public string? ClaveOrigen { get; set; }

    [Required(ErrorMessage = "Elige la alternativa.")]
    [Display(Name = "Alternativa propuesta")]
    public string? ClaveAlternativa { get; set; }
}
