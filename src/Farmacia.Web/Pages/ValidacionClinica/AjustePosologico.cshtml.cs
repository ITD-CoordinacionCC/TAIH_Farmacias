using System.ComponentModel.DataAnnotations;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Pages.ValidacionClinica;

/// <summary>CDU-12: sugiere ajustar la dosis por falla renal o hepática y registra la decisión del farmacéutico.</summary>
[Authorize(Roles = RolesWeb.AjustePosologico)]
public sealed class AjustePosologicoModel(FarmaciaApiClient api) : PaginaFarmacia
{
    private const string Ruta = "api/validacion-clinica/ajuste-posologico";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioAjuste Formulario { get; set; } = new();

    [BindProperty]
    public FormularioDecision Decision { get; set; } = new();

    public AjustePosologico? Ajuste { get; private set; }

    public bool PuedeDecidir => PuedeHacer(RolesWeb.DecidirAjuste) && Ajuste?.Estado == EstadoAjustePosologico.PendienteDecision;

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var resultado = await api.GetAsync<AjustePosologico>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
            if (Correcto(resultado))
            {
                Ajuste = resultado.Datos;
            }
        }
    }

    public async Task<IActionResult> OnPostEvaluarAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido(nameof(Formulario)))
        {
            return Page();
        }

        var f = Formulario;
        var hayLaboratorios = f.Tfg is not null || f.CreatininaSerica is not null || f.Alt is not null || f.Ast is not null
                              || f.BilirrubinaTotal is not null || !string.IsNullOrWhiteSpace(f.ChildPugh);

        var resultado = await api.PostAsync<AjustePosologico>(Ruta, "ajustePosologico", new
        {
            folioReceta = f.FolioReceta,
            evaluadoPor = PersonalUuid,
            laboratorios = hayLaboratorios
                ? new { tfg = f.Tfg, creatininaSerica = f.CreatininaSerica, alt = f.Alt, ast = f.Ast, bilirrubinaTotal = f.BilirrubinaTotal, childPugh = f.ChildPugh }
                : null
        }, cancelacion);

        if (!Correcto(resultado))
        {
            return Page();
        }

        // Si hubo sugerencia queda un folio para decidir después; si no, se muestra el resultado aquí mismo.
        if (resultado.Datos?.FolioAjuste is { Length: > 0 } folio)
        {
            Exito = $"Se generó la sugerencia {folio}.";
            return RedirectToPage(new { folio });
        }

        Ajuste = resultado.Datos;
        return Page();
    }

    public async Task<IActionResult> OnPostDecidirAsync(CancellationToken cancelacion)
    {
        if (!PuedeHacer(RolesWeb.DecidirAjuste))
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(Folio) || !FormularioValido(nameof(Decision)))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PutAsync<AjustePosologico>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/decision", "ajustePosologico", new
        {
            decision = Decision.Decision,
            personalUuid = PersonalUuid,
            motivo = Decision.Motivo
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        Exito = $"Decisión registrada: {Formato.Texto(Decision.Decision).ToLowerInvariant()}.";
        return RedirectToPage(new { folio = Folio });
    }
}

public sealed class FormularioAjuste
{
    [Required(ErrorMessage = "Escribe el folio de la receta.")]
    [StringLength(30)]
    [Display(Name = "Folio de receta")]
    public string FolioReceta { get; set; } = string.Empty;

    [Range(0, 200)]
    [Display(Name = "TFG (mL/min)")]
    public decimal? Tfg { get; set; }

    [Range(0, 30)]
    [Display(Name = "Creatinina sérica (mg/dL)")]
    public decimal? CreatininaSerica { get; set; }

    [Range(0, 10000)]
    [Display(Name = "ALT (U/L)")]
    public decimal? Alt { get; set; }

    [Range(0, 10000)]
    [Display(Name = "AST (U/L)")]
    public decimal? Ast { get; set; }

    [Range(0, 50)]
    [Display(Name = "Bilirrubina total (mg/dL)")]
    public decimal? BilirrubinaTotal { get; set; }

    [RegularExpression("^[ABCabc]?$", ErrorMessage = "Child-Pugh es A, B o C.")]
    [Display(Name = "Child-Pugh")]
    public string? ChildPugh { get; set; }
}

public sealed class FormularioDecision
{
    [Required(ErrorMessage = "Elige si aceptas o rechazas la sugerencia.")]
    public string Decision { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Motivo")]
    public string? Motivo { get; set; }
}
