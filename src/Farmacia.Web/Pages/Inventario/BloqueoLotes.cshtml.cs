using System.ComponentModel.DataAnnotations;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>CDU-15: bloquea, retira o libera un lote por alerta sanitaria.</summary>
[Authorize(Roles = RolesWeb.BloqueoLotes)]
public sealed class BloqueoLotesModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    [BindProperty]
    public FormularioBloqueo Formulario { get; set; } = new();

    public BloqueoLote? Resultado { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public IReadOnlyList<LoteSemaforo> Lotes { get; private set; } = [];

    public List<SelectListItem> Acciones { get; } = CatalogoService.Opciones(typeof(AccionLote));

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarListasAsync(cancelacion);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (FormularioValido())
        {
            var f = Formulario;
            var resultado = await api.PostAsync<BloqueoLote>("api/lotes/bloqueos", "bloqueoLote", new
            {
                claveMedicamento = f.ClaveMedicamento,
                numeroLote = f.NumeroLote,
                accion = f.Accion,
                motivo = f.Motivo,
                folioAlertaSanitaria = f.FolioAlertaSanitaria,
                personalUuid = PersonalUuid
            }, cancelacion);

            if (Correcto(resultado))
            {
                Resultado = resultado.Datos;
            }
        }

        await CargarListasAsync(cancelacion);
        return Page();
    }

    private async Task CargarListasAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        Lotes = await catalogo.LotesAsync(cancelacion);
    }
}

public sealed class FormularioBloqueo
{
    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe el número de lote.")]
    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required]
    [Display(Name = "Acción")]
    public string Accion { get; set; } = AccionLote.Bloquear;

    [Required(ErrorMessage = "Escribe el motivo.")]
    [StringLength(500)]
    [Display(Name = "Motivo")]
    public string? Motivo { get; set; }

    [StringLength(60)]
    [Display(Name = "Folio de la alerta sanitaria")]
    public string? FolioAlertaSanitaria { get; set; }
}
