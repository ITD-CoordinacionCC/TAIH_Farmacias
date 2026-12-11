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

/// <summary>CDU-20: baja técnica de piezas caducadas, dañadas o que perdieron la cadena de frío.</summary>
[Authorize(Roles = RolesWeb.BajasTecnicas)]
public sealed class BajasTecnicasModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    private const string Ruta = "api/bajas-tecnicas";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioBaja Formulario { get; set; } = new();

    public BajaTecnica? Baja { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public IReadOnlyList<LoteSemaforo> Lotes { get; private set; } = [];

    public List<SelectListItem> Motivos { get; } = CatalogoService.Opciones(typeof(MotivoBajaTecnica));

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarListasAsync(cancelacion);
        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var resultado = await api.GetAsync<BajaTecnica>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
            if (Correcto(resultado))
            {
                Baja = resultado.Datos;
            }
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        var f = Formulario;
        var resultado = await api.PostAsync<BajaTecnica>(Ruta, "bajaTecnica", new
        {
            claveMedicamento = f.ClaveMedicamento,
            numeroLote = f.NumeroLote,
            motivo = f.Motivo,
            cantidad = f.Cantidad,
            personalUuid = PersonalUuid,
            folioReferencia = f.FolioReferencia,
            observaciones = f.Observaciones
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        Exito = $"Baja {resultado.Datos!.FolioBaja} registrada.";
        return RedirectToPage(new { folio = resultado.Datos.FolioBaja });
    }

    private async Task CargarListasAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        Lotes = await catalogo.LotesAsync(cancelacion);
    }
}

public sealed class FormularioBaja
{
    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe el número de lote.")]
    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required(ErrorMessage = "Elige el motivo.")]
    [Display(Name = "Motivo")]
    public string? Motivo { get; set; }

    [Range(1, 100000, ErrorMessage = "La cantidad debe ser mayor que cero.")]
    [Display(Name = "Cantidad (vacío: todo el lote)")]
    public int? Cantidad { get; set; }

    [StringLength(30)]
    [Display(Name = "Folio de referencia")]
    public string? FolioReferencia { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
