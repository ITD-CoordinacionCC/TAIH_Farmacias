using System.ComponentModel.DataAnnotations;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Controlados;

/// <summary>CDU-18 (resguardo físico): custodio de cada almacén y ubicación de los lotes en bóveda, anaquel o refrigerador.</summary>
[Authorize(Roles = RolesWeb.Resguardos)]
public sealed class ResguardosModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Almacen { get; set; }

    [BindProperty]
    public FormularioCustodia Custodia { get; set; } = new();

    [BindProperty]
    public FormularioResguardo Resguardo { get; set; } = new();

    public IReadOnlyList<Custodia>? Custodias { get; private set; }

    public List<SelectListItem> Almacenes { get; private set; } = [];

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public List<SelectListItem> TiposResguardo { get; } = CatalogoService.Opciones(typeof(TipoResguardo));

    public bool PuedeAsignarCustodia => PuedeHacer(RolesWeb.AsignarCustodia);

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarListasAsync(cancelacion);
        Almacen ??= catalogo.Almacenes.FirstOrDefault();
        Custodia.Almacen ??= Almacen;
        Resguardo.Almacen ??= Almacen;

        if (!string.IsNullOrWhiteSpace(Almacen))
        {
            var resultado = await api.GetAsync<List<Custodia>>(FarmaciaApiClient.Ruta("api/custodias", ("almacen", Almacen)), cancelacion);
            if (Correcto(resultado))
            {
                Custodias = resultado.Datos ?? [];
            }
        }
    }

    public async Task<IActionResult> OnPostCustodiaAsync(CancellationToken cancelacion)
    {
        if (!PuedeAsignarCustodia)
        {
            return Forbid();
        }

        if (!FormularioValido(nameof(Custodia)))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<Custodia>("api/custodias", "custodia", new
        {
            almacen = Custodia.Almacen,
            personalUuid = string.IsNullOrWhiteSpace(Custodia.PersonalUuid) ? PersonalUuid : Custodia.PersonalUuid,
            cargo = Custodia.Cargo,
            observaciones = Custodia.Observaciones
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        Exito = $"Custodia de {Custodia.Almacen} asignada.";
        return RedirectToPage(new { almacen = Custodia.Almacen });
    }

    public async Task<IActionResult> OnPostResguardoAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido(nameof(Resguardo)))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<Resguardo>("api/resguardos", "resguardo", new
        {
            claveMedicamento = Resguardo.ClaveMedicamento,
            numeroLote = Resguardo.NumeroLote,
            almacen = Resguardo.Almacen,
            ubicacionFisica = Resguardo.UbicacionFisica,
            tipoResguardo = Resguardo.TipoResguardo,
            personalUuid = PersonalUuid,
            observaciones = Resguardo.Observaciones
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        var r = resultado.Datos!;
        Exito = $"Resguardo {r.FolioResguardo}: el lote {r.NumeroLote} pasó de «{r.UbicacionAnterior ?? "sin ubicación"}» a «{r.UbicacionFisica}».";
        return RedirectToPage(new { almacen = Resguardo.Almacen });
    }

    private async Task CargarListasAsync(CancellationToken cancelacion)
    {
        Almacenes = catalogo.OpcionesAlmacenes();
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
    }
}

public sealed class FormularioCustodia
{
    [Required(ErrorMessage = "Elige el almacén.")]
    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [StringLength(100)]
    [Display(Name = "Custodio (UUID del personal)")]
    public string? PersonalUuid { get; set; }

    [Required(ErrorMessage = "Escribe el cargo del custodio.")]
    [StringLength(100)]
    [Display(Name = "Cargo")]
    public string? Cargo { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}

public sealed class FormularioResguardo
{
    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe el número de lote.")]
    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required(ErrorMessage = "Elige el almacén.")]
    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [Required(ErrorMessage = "Escribe la ubicación física.")]
    [StringLength(100)]
    [Display(Name = "Ubicación física")]
    public string? UbicacionFisica { get; set; }

    [Required]
    [Display(Name = "Tipo de resguardo")]
    public string TipoResguardo { get; set; } = global::Farmacia.Dispensacion.Domain.Enums.TipoResguardo.Boveda;

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
