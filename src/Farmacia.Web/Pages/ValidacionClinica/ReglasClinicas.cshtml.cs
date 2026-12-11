using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.ValidacionClinica;

/// <summary>CDU-30: reglas que usa el motor de validación (interacciones, dosis máximas y alertas LASA).</summary>
[Authorize(Roles = RolesWeb.ReglasClinicas)]
public sealed class ReglasClinicasModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    private const string Ruta = "api/validacion-clinica";

    public const string Interacciones = "interacciones";
    public const string Dosis = "dosis";
    public const string Lasa = "lasa";

    [BindProperty(SupportsGet = true)]
    public string Tipo { get; set; } = Interacciones;

    [BindProperty(SupportsGet = true)]
    public long? Editar { get; set; }

    [BindProperty]
    public FormularioInteraccion Interaccion { get; set; } = new();

    [BindProperty]
    public FormularioDosis ReglaDosis { get; set; } = new();

    [BindProperty]
    public FormularioLasa AlertaLasa { get; set; } = new();

    public IReadOnlyList<ReglaInteraccion> ReglasInteraccion { get; private set; } = [];

    public IReadOnlyList<ReglaDosis> ReglasDosis { get; private set; } = [];

    public IReadOnlyList<AlertaLasaRegla> AlertasLasa { get; private set; } = [];

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public IReadOnlyDictionary<string, string> Nombres { get; private set; } = new Dictionary<string, string>();

    public bool PuedeConfigurar => PuedeHacer(RolesWeb.ConfigurarReglasClinicas);

    public static List<SelectListItem> Severidades => CatalogoService.Opciones(["LEVE", "MODERADA", "GRAVE", "CONTRAINDICADA"]);
    public static List<SelectListItem> GruposEtarios => CatalogoService.Opciones(["NEONATO", "PEDIATRICO", "ADULTO", "GERIATRICO"]);
    public static List<SelectListItem> Periodos => [new("Por toma", "DOSIS"), new("Por día", "DIA")];
    public static List<SelectListItem> TiposSimilitud => CatalogoService.Opciones(["NOMBRE", "APARIENCIA", "FONETICA", "MIXTA"]);

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarAsync(cancelacion);
        if (Editar is not { } id)
        {
            return;
        }

        switch (Tipo)
        {
            case Interacciones when ReglasInteraccion.FirstOrDefault(r => r.Id == id) is { } r:
                Interaccion = new FormularioInteraccion { Id = r.Id, ClaveA = r.ClaveMedicamentoA, ClaveB = r.ClaveMedicamentoB, Severidad = r.Severidad, Descripcion = r.Descripcion, Recomendacion = r.Recomendacion, Activa = r.Activa };
                break;
            case Dosis when ReglasDosis.FirstOrDefault(r => r.Id == id) is { } d:
                ReglaDosis = new FormularioDosis { Id = d.Id, ClaveMedicamento = d.ClaveMedicamento, GrupoEtario = d.GrupoEtario, DosisMaxima = d.DosisMaxima, UnidadMedida = d.UnidadMedida, PeriodoReferencia = d.PeriodoReferencia, Activa = d.Activa };
                break;
            case Lasa when AlertasLasa.FirstOrDefault(r => r.Id == id) is { } l:
                AlertaLasa = new FormularioLasa { Id = l.Id, ClaveA = l.ClaveA, ClaveB = l.ClaveB, TipoSimilitud = l.TipoSimilitud, Descripcion = l.Descripcion, MedidaPrevencion = l.MedidaPrevencion, Activa = l.Activa };
                break;
        }
    }

    public Task<IActionResult> OnPostInteraccionAsync(CancellationToken cancelacion) =>
        GuardarAsync(nameof(Interaccion), Interacciones, "reglas-interacciones", "reglaInteraccion", Interaccion.Id, new
        {
            claveA = Interaccion.ClaveA,
            claveB = Interaccion.ClaveB,
            severidad = Interaccion.Severidad,
            descripcion = Interaccion.Descripcion,
            recomendacion = Interaccion.Recomendacion,
            activa = Interaccion.Activa
        }, cancelacion);

    public Task<IActionResult> OnPostDosisAsync(CancellationToken cancelacion) =>
        GuardarAsync(nameof(ReglaDosis), Dosis, "reglas-dosis-maximas", "reglaDosisMaxima", ReglaDosis.Id, new
        {
            claveMedicamento = ReglaDosis.ClaveMedicamento,
            grupoEtario = ReglaDosis.GrupoEtario,
            dosisMaxima = ReglaDosis.DosisMaxima,
            unidadMedida = ReglaDosis.UnidadMedida,
            periodoReferencia = ReglaDosis.PeriodoReferencia,
            observaciones = ReglaDosis.Observaciones,
            activa = ReglaDosis.Activa
        }, cancelacion);

    public Task<IActionResult> OnPostLasaAsync(CancellationToken cancelacion) =>
        GuardarAsync(nameof(AlertaLasa), Lasa, "alertas-lasa", "alertaLasa", AlertaLasa.Id, new
        {
            claveA = AlertaLasa.ClaveA,
            claveB = AlertaLasa.ClaveB,
            tipoSimilitud = AlertaLasa.TipoSimilitud,
            descripcion = AlertaLasa.Descripcion,
            medidaPrevencion = AlertaLasa.MedidaPrevencion,
            activa = AlertaLasa.Activa
        }, cancelacion);

    private async Task<IActionResult> GuardarAsync(string formulario, string tipo, string recurso, string tipoContrato, long? id, object cuerpo, CancellationToken cancelacion)
    {
        if (!PuedeConfigurar)
        {
            return Forbid();
        }

        Tipo = tipo;
        if (!FormularioValido(formulario))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var resultado = id is { } existente
            ? await api.PutAsync<object>($"{Ruta}/{recurso}/{existente}", tipoContrato, cuerpo, cancelacion)
            : await api.PostAsync<object>($"{Ruta}/{recurso}", tipoContrato, cuerpo, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = id is null ? "Regla agregada." : "Regla actualizada.";
        return RedirectToPage(new { tipo });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        var medicamentos = await catalogo.MedicamentosAsync(cancelacion);
        Medicamentos = medicamentos.Select(m => new SelectListItem(m.Descripcion, m.ClaveMedicamento)).ToList();
        Nombres = medicamentos.ToDictionary(m => m.ClaveMedicamento, m => m.DenominacionGenerica ?? m.ClaveMedicamento);

        switch (Tipo)
        {
            case Dosis:
                var dosis = await api.GetAsync<List<ReglaDosis>>($"{Ruta}/reglas-dosis-maximas", cancelacion);
                if (Correcto(dosis)) ReglasDosis = dosis.Datos ?? [];
                break;
            case Lasa:
                var lasa = await api.GetAsync<List<AlertaLasaRegla>>($"{Ruta}/alertas-lasa", cancelacion);
                if (Correcto(lasa)) AlertasLasa = lasa.Datos ?? [];
                break;
            default:
                Tipo = Interacciones;
                var interacciones = await api.GetAsync<List<ReglaInteraccion>>($"{Ruta}/reglas-interacciones", cancelacion);
                if (Correcto(interacciones)) ReglasInteraccion = interacciones.Datos ?? [];
                break;
        }
    }

    public string Nombre(string clave) => Nombres.GetValueOrDefault(clave, clave);
}

public sealed class FormularioInteraccion
{
    public long? Id { get; set; }

    [Required(ErrorMessage = "Elige el primer medicamento.")]
    [Display(Name = "Medicamento A")]
    public string? ClaveA { get; set; }

    [Required(ErrorMessage = "Elige el segundo medicamento.")]
    [Display(Name = "Medicamento B")]
    public string? ClaveB { get; set; }

    [Required(ErrorMessage = "Elige la severidad.")]
    [Display(Name = "Severidad")]
    public string? Severidad { get; set; }

    [Required(ErrorMessage = "Describe la interacción.")]
    [StringLength(1000)]
    [Display(Name = "Descripción")]
    public string? Descripcion { get; set; }

    [StringLength(1000)]
    [Display(Name = "Recomendación")]
    public string? Recomendacion { get; set; }

    [Display(Name = "Activa")]
    public bool Activa { get; set; } = true;
}

public sealed class FormularioDosis
{
    public long? Id { get; set; }

    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Elige el grupo etario.")]
    [Display(Name = "Grupo etario")]
    public string? GrupoEtario { get; set; } = "ADULTO";

    [Required(ErrorMessage = "Escribe la dosis máxima.")]
    [Range(0.0001, 1000000, ErrorMessage = "La dosis máxima debe ser mayor que cero.")]
    [Display(Name = "Dosis máxima")]
    public decimal? DosisMaxima { get; set; }

    [Required(ErrorMessage = "Escribe la unidad.")]
    [StringLength(20)]
    [Display(Name = "Unidad")]
    public string? UnidadMedida { get; set; } = "mg";

    [Display(Name = "Periodo")]
    public string? PeriodoReferencia { get; set; } = "DIA";

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    [Display(Name = "Activa")]
    public bool Activa { get; set; } = true;
}

public sealed class FormularioLasa
{
    public long? Id { get; set; }

    [Required(ErrorMessage = "Elige el primer medicamento.")]
    [Display(Name = "Medicamento A")]
    public string? ClaveA { get; set; }

    [Required(ErrorMessage = "Elige el segundo medicamento.")]
    [Display(Name = "Medicamento B")]
    public string? ClaveB { get; set; }

    [Required(ErrorMessage = "Elige el tipo de similitud.")]
    [Display(Name = "Tipo de similitud")]
    public string? TipoSimilitud { get; set; }

    [Required(ErrorMessage = "Describe el parecido.")]
    [StringLength(1000)]
    [Display(Name = "Descripción")]
    public string? Descripcion { get; set; }

    [StringLength(1000)]
    [Display(Name = "Medida de prevención")]
    public string? MedidaPrevencion { get; set; }

    [Display(Name = "Activa")]
    public bool Activa { get; set; } = true;
}
