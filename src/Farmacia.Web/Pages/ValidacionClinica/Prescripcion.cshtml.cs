using System.ComponentModel.DataAnnotations;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.ValidacionClinica;

/// <summary>CDU-11: valida dosis máxima, vía de administración, alto riesgo y LASA de una prescripción.</summary>
[Authorize(Roles = RolesWeb.ValidacionPrescripcion)]
public sealed class PrescripcionModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 5;

    [BindProperty]
    public FormularioPrescripcion Formulario { get; set; } = new();

    public ValidacionPrescripcionResultado? Resultado { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public List<SelectListItem> GruposEtarios { get; } = CatalogoService.Opciones(typeof(GrupoEtario));

    public async Task OnGetAsync(CancellationToken cancelacion) =>
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        var partidas = Formulario.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Agrega al menos un medicamento.");
        }

        if (!FormularioValido())
        {
            return Page();
        }

        var resultado = await api.PostAsync<ValidacionPrescripcionResultado>("api/validacion-clinica/prescripcion", "validacionPrescripcion", new
        {
            pacienteUuid = Formulario.PacienteUuid,
            folioReceta = Formulario.FolioReceta,
            grupoEtario = Formulario.GrupoEtario,
            evaluadoPor = PersonalUuid,
            partidas = partidas.Select(p => new
            {
                claveMedicamento = p.ClaveMedicamento,
                dosis = p.Dosis,
                viaAdministracion = p.ViaAdministracion,
                frecuenciaHoras = p.FrecuenciaHoras
            })
        }, cancelacion);

        if (Correcto(resultado))
        {
            Resultado = resultado.Datos;
        }

        return Page();
    }
}

public sealed class FormularioPrescripcion
{
    [Display(Name = "Paciente (UUID)")]
    [StringLength(100)]
    public string? PacienteUuid { get; set; }

    [Display(Name = "Folio de receta")]
    [StringLength(30)]
    public string? FolioReceta { get; set; }

    [Required(ErrorMessage = "Elige el grupo etario.")]
    [Display(Name = "Grupo etario")]
    public string GrupoEtario { get; set; } = global::Farmacia.Dispensacion.Domain.Enums.GrupoEtario.Adulto;

    public List<PartidaPrescripcion> Partidas { get; set; } =
        Enumerable.Range(0, PrescripcionModel.Renglones).Select(_ => new PartidaPrescripcion()).ToList();
}

public sealed class PartidaPrescripcion
{
    public string? ClaveMedicamento { get; set; }

    [StringLength(40)]
    public string? Dosis { get; set; }

    [StringLength(30)]
    public string? ViaAdministracion { get; set; }

    [Range(1, 168, ErrorMessage = "La frecuencia va de 1 a 168 horas.")]
    public int? FrecuenciaHoras { get; set; }
}
