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

/// <summary>CDU-13: asientos del libro oficial de narcóticos con saldo continuo. Los asientos no se editan.</summary>
[Authorize(Roles = RolesWeb.LibroControl)]
public sealed class LibroControlModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Clave { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Lote { get; set; }

    [BindProperty]
    public FormularioAsiento Formulario { get; set; } = new();

    public IReadOnlyList<AsientoLibro>? Asientos { get; private set; }

    public List<SelectListItem> Controlados { get; private set; } = [];

    public List<SelectListItem> Almacenes { get; private set; } = [];

    public List<SelectListItem> TiposRegistro { get; } = CatalogoService.Opciones(typeof(TipoRegistroControl));

    public List<SelectListItem> Sentidos { get; } = CatalogoService.Opciones(typeof(SentidoAjuste));

    public bool PuedeRegistrar => PuedeHacer(RolesWeb.RegistrarAsientoLibro);

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarListasAsync(cancelacion);
        Formulario.ClaveMedicamento ??= Clave;
        Formulario.NumeroLote ??= Lote;

        if (!string.IsNullOrWhiteSpace(Clave))
        {
            var resultado = await api.GetAsync<List<AsientoLibro>>(
                FarmaciaApiClient.Ruta("api/libro-control", ("claveMedicamento", Clave), ("numeroLote", Lote)), cancelacion);
            if (Correcto(resultado))
            {
                Asientos = resultado.Datos ?? [];
            }
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (!PuedeRegistrar)
        {
            return Forbid();
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        var f = Formulario;
        var resultado = await api.PostAsync<AsientoLibro>("api/libro-control/asientos", "asientoLibroControl", new
        {
            claveMedicamento = f.ClaveMedicamento,
            numeroLote = f.NumeroLote,
            tipoRegistro = f.TipoRegistro,
            cantidad = f.Cantidad,
            sentido = f.TipoRegistro == TipoRegistroControl.Ajuste ? f.Sentido : null,
            folioReceta = f.FolioReceta,
            cedulaMedico = f.CedulaMedico,
            almacen = f.Almacen,
            observaciones = f.Observaciones,
            personalUuid = PersonalUuid
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarListasAsync(cancelacion);
            return Page();
        }

        var asiento = resultado.Datos!;
        Exito = $"Asiento {asiento.FolioAsiento} registrado. Saldo del lote: {asiento.SaldoResultante}.";
        return RedirectToPage(new { clave = f.ClaveMedicamento, lote = f.NumeroLote });
    }

    private async Task CargarListasAsync(CancellationToken cancelacion)
    {
        Controlados = await catalogo.OpcionesMedicamentosAsync(soloControlados: true, cancelacion);
        Almacenes = catalogo.OpcionesAlmacenes();
    }
}

public sealed class FormularioAsiento
{
    [Required(ErrorMessage = "Elige el medicamento controlado.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe el número de lote.")]
    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required]
    [Display(Name = "Tipo de movimiento")]
    public string TipoRegistro { get; set; } = TipoRegistroControl.Entrada;

    [Required(ErrorMessage = "Escribe la cantidad.")]
    [Range(1, 100000, ErrorMessage = "La cantidad debe ser mayor que cero.")]
    [Display(Name = "Cantidad")]
    public int? Cantidad { get; set; }

    [Display(Name = "Sentido del ajuste")]
    public string? Sentido { get; set; }

    [StringLength(30)]
    [Display(Name = "Folio de receta")]
    public string? FolioReceta { get; set; }

    [StringLength(20)]
    [Display(Name = "Cédula del médico")]
    public string? CedulaMedico { get; set; }

    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
