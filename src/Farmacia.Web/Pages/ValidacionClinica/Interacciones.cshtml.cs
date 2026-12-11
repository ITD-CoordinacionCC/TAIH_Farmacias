using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.ValidacionClinica;

/// <summary>CDU-10 (Issue #11): detección no bloqueante de interacciones medicamentosas y duplicidades terapéuticas.</summary>
[Authorize(Roles = RolesWeb.Interacciones)]
public sealed class InteraccionesModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 5;

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioInteracciones Formulario { get; set; } = new();

    public EvaluacionInteraccionesResultado? Evaluacion { get; private set; }
    public IReadOnlyList<EvaluacionClinicaHistorialWeb> Historial { get; private set; } = [];
    public IReadOnlyList<ReglaInteraccionWeb> Reglas { get; private set; } = [];
    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarCatalogosYConsultasAsync(cancelacion);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        var partidas = Formulario.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Selecciona al menos un medicamento para analizar.");
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarCatalogosYConsultasAsync(cancelacion);
            return Page();
        }

        var f = Formulario;
        var res = await api.PostAsync<EvaluacionInteraccionesResultado>(
            "api/validacion-clinica/interacciones",
            "evaluacionClinica",
            new
            {
                pacienteUuid = f.PacienteUuid.Trim(),
                folioReceta = string.IsNullOrWhiteSpace(f.FolioReceta) ? null : f.FolioReceta.Trim(),
                evaluadoPor = PersonalUuid,
                partidas = partidas.Select(p => new { claveMedicamento = p.ClaveMedicamento })
            },
            cancelacion);

        if (Correcto(res))
        {
            Evaluacion = res.Datos;
            if (!string.IsNullOrWhiteSpace(f.FolioReceta))
            {
                Folio = f.FolioReceta.Trim();
            }
        }

        await CargarCatalogosYConsultasAsync(cancelacion);
        return Page();
    }

    private async Task CargarCatalogosYConsultasAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);

        var resReglas = await api.GetAsync<List<ReglaInteraccionWeb>>("api/validacion-clinica/reglas-interacciones", cancelacion);
        if (resReglas.Exito && resReglas.Datos is not null)
        {
            Reglas = resReglas.Datos;
        }

        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var resEval = await api.GetAsync<List<EvaluacionClinicaHistorialWeb>>(
                $"api/validacion-clinica/evaluaciones/{FarmaciaApiClient.Segmento(Folio)}",
                cancelacion);
            if (Correcto(resEval) && resEval.Datos is not null)
            {
                Historial = resEval.Datos;
            }
        }
    }
}

public sealed class FormularioInteracciones
{
    [Required(ErrorMessage = "Escribe el UUID del paciente.")]
    [Display(Name = "Paciente (UUID)")]
    [StringLength(100)]
    public string PacienteUuid { get; set; } = string.Empty;

    [Display(Name = "Folio de receta (opcional: guarda evaluación en BD)")]
    [StringLength(50)]
    public string? FolioReceta { get; set; }

    public List<PartidaInteraccionWeb> Partidas { get; set; } =
        Enumerable.Range(0, InteraccionesModel.Renglones).Select(_ => new PartidaInteraccionWeb()).ToList();
}

public sealed class PartidaInteraccionWeb
{
    public string? ClaveMedicamento { get; set; }
}
