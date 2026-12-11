using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>
/// CDU-29: auditoría física cíclica. La hoja de conteo no muestra el saldo del sistema (conteo a ciegas); al registrar
/// lo contado, la API calcula las diferencias y aplica los ajustes justificados.
/// </summary>
[Authorize(Roles = RolesWeb.AuditoriasInventario)]
public sealed class AuditoriasModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    private const string Ruta = "api/auditorias-inventario";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioNuevaAuditoria Nueva { get; set; } = new();

    [BindProperty]
    public List<ConteoRenglon> Conteos { get; set; } = [];

    public HojaAuditoria? Hoja { get; private set; }

    public List<SelectListItem> Almacenes { get; private set; } = [];

    public bool HojaAbierta => Hoja is not null && Hoja.Renglones.Any(r => r.CantidadFisica is null);

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public async Task<IActionResult> OnPostIniciarAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido(nameof(Nueva)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<HojaAuditoria>(Ruta, "auditoriaInventario", new
        {
            almacen = Nueva.Almacen,
            ubicacionFisica = Nueva.UbicacionFisica,
            creadoPor = PersonalUuid
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = $"Hoja de conteo {resultado.Datos!.Folio} generada con {resultado.Datos.Renglones.Count} renglones.";
        return RedirectToPage(new { folio = resultado.Datos.Folio });
    }

    public async Task<IActionResult> OnPostConteosAsync(CancellationToken cancelacion)
    {
        var capturados = Conteos.Where(c => c.CantidadFisica is not null).ToList();
        if (string.IsNullOrWhiteSpace(Folio) || capturados.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Captura la cantidad contada de al menos un renglón.");
        }

        if (!FormularioValido(nameof(Conteos)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<HojaAuditoria>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio!)}/conteos", "conteoInventario", new
        {
            personalUuid = PersonalUuid,
            conteos = capturados.Select(c => new { detalleId = c.DetalleId, cantidadFisica = c.CantidadFisica, justificacion = c.Justificacion })
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var diferencias = resultado.Datos!.Renglones.Count(r => r.Diferencia is not null and not 0);
        Exito = diferencias == 0 ? "Conteo registrado sin diferencias." : $"Conteo registrado con {diferencias} diferencias ajustadas.";
        return RedirectToPage(new { folio = Folio });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Almacenes = catalogo.OpcionesAlmacenes();
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var hoja = await api.GetAsync<HojaAuditoria>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
        if (Correcto(hoja))
        {
            Hoja = hoja.Datos;
        }
    }
}

public sealed class FormularioNuevaAuditoria
{
    [Required(ErrorMessage = "Elige el almacén.")]
    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [StringLength(100)]
    [Display(Name = "Ubicación (opcional)")]
    public string? UbicacionFisica { get; set; }
}

public sealed class ConteoRenglon
{
    public long DetalleId { get; set; }

    [Range(0, 1000000, ErrorMessage = "La cantidad contada no puede ser negativa.")]
    public int? CantidadFisica { get; set; }

    [StringLength(500)]
    public string? Justificacion { get; set; }
}
