using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>CDU-28: altas y cambios de claves del cuadro básico, y bitácora de cambios del catálogo.</summary>
[Authorize(Roles = RolesWeb.AdministrarCatalogo)]
public sealed class AdministrarCatalogoModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public static readonly string[] Vias = ["ORAL", "INTRAVENOSA", "INTRAMUSCULAR", "SUBCUTANEA", "TOPICA", "INHALADA", "RECTAL", "OFTALMICA"];

    [BindProperty(SupportsGet = true)]
    public string? Busqueda { get; set; }

    /// <summary>Medicamento que se está editando; vacío para una alta.</summary>
    [BindProperty(SupportsGet = true)]
    public long? Editar { get; set; }

    [BindProperty]
    public FormularioMedicamento Formulario { get; set; } = new();

    public IReadOnlyList<MedicamentoAdministracion> Medicamentos { get; private set; } = [];

    /// <summary>Vías para elegir: las comunes y las que ya tenga el medicamento que se edita.</summary>
    public IEnumerable<string> ViasDisponibles => Vias.Union(Formulario.Vias);

    public IReadOnlyList<CambioCatalogo> Cambios { get; private set; } = [];

    public List<SelectListItem> Fracciones { get; } =
    [
        new("No controlado", ""), new("Fracción I", "I"), new("Fracción II", "II"), new("Fracción III", "III")
    ];

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarAsync(cancelacion);
        if (Editar is { } id && Medicamentos.FirstOrDefault(m => m.Id == id) is { } m)
        {
            Formulario = FormularioMedicamento.Desde(m);
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (Formulario.Vias.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Elige al menos una vía de administración.");
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var f = Formulario;
        var cuerpo = new
        {
            claveInstitucional = f.ClaveInstitucional,
            denominacionGenerica = f.DenominacionGenerica,
            concentracion = f.Concentracion,
            presentacion = f.Presentacion,
            viasAdministracion = f.Vias,
            grupoTerapeutico = f.GrupoTerapeutico,
            fraccionControlada = string.IsNullOrWhiteSpace(f.FraccionControlada) ? null : f.FraccionControlada,
            requiereRedFria = f.RequiereRedFria,
            altoRiesgo = f.AltoRiesgo,
            activo = f.Activo
        };

        var resultado = f.Id is { } id
            ? await api.PutAsync<MedicamentoAdministracion>($"api/medicamentos/{id}", "medicamento", cuerpo, cancelacion)
            : await api.PostAsync<MedicamentoAdministracion>("api/medicamentos", "medicamento", cuerpo, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        catalogo.InvalidarMedicamentos();
        Exito = f.Id is null
            ? $"Se dio de alta la clave {resultado.Datos!.ClaveInstitucional}."
            : $"Se actualizó la clave {resultado.Datos!.ClaveInstitucional}.";
        return RedirectToPage(new { busqueda = Busqueda });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        var medicamentos = await api.GetAsync<List<MedicamentoAdministracion>>(
            FarmaciaApiClient.Ruta("api/medicamentos/administracion", ("busqueda", Busqueda)), cancelacion);
        if (Correcto(medicamentos))
        {
            Medicamentos = medicamentos.Datos ?? [];
        }

        var desde = DateTime.Now.AddDays(-30).ToString("yyyy-MM-dd");
        var cambios = await api.GetAsync<List<CambioCatalogo>>(FarmaciaApiClient.Ruta("api/medicamentos/cambios", ("desde", desde)), cancelacion);
        if (Correcto(cambios))
        {
            Cambios = (cambios.Datos ?? []).OrderByDescending(c => c.Fecha).Take(20).ToList();
        }
    }
}

public sealed class FormularioMedicamento
{
    public long? Id { get; set; }

    [Required(ErrorMessage = "Escribe la clave institucional.")]
    [RegularExpression(@"^[0-9.\s-]{12,20}$", ErrorMessage = "La clave institucional lleva de 12 a 14 dígitos.")]
    [Display(Name = "Clave institucional")]
    public string? ClaveInstitucional { get; set; }

    [Required(ErrorMessage = "Escribe la denominación genérica.")]
    [StringLength(200)]
    [Display(Name = "Denominación genérica")]
    public string? DenominacionGenerica { get; set; }

    [Required(ErrorMessage = "Escribe la concentración.")]
    [StringLength(100)]
    [Display(Name = "Concentración")]
    public string? Concentracion { get; set; }

    [Required(ErrorMessage = "Escribe la presentación.")]
    [StringLength(200)]
    [Display(Name = "Presentación")]
    public string? Presentacion { get; set; }

    public List<string> Vias { get; set; } = [];

    [StringLength(150)]
    [Display(Name = "Grupo terapéutico")]
    public string? GrupoTerapeutico { get; set; }

    [Display(Name = "Fracción controlada")]
    public string? FraccionControlada { get; set; }

    [Display(Name = "Requiere red fría")]
    public bool RequiereRedFria { get; set; }

    [Display(Name = "Alto riesgo")]
    public bool AltoRiesgo { get; set; }

    [Display(Name = "Activo")]
    public bool Activo { get; set; } = true;

    public static FormularioMedicamento Desde(MedicamentoAdministracion m) => new()
    {
        Id = m.Id,
        ClaveInstitucional = m.ClaveInstitucional,
        DenominacionGenerica = m.DenominacionGenerica,
        Concentracion = m.Concentracion,
        Presentacion = m.Presentacion,
        Vias = (m.ViasAdministracion ?? []).ToList(),
        GrupoTerapeutico = m.GrupoTerapeutico,
        FraccionControlada = m.FraccionControlada,
        RequiereRedFria = m.RequiereRedFria,
        AltoRiesgo = m.AltoRiesgo,
        Activo = m.Activo
    };
}
