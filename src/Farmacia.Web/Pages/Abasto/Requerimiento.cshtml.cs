using System.ComponentModel.DataAnnotations;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Abasto;

/// <summary>
/// CDU-21: detalle de un requerimiento con su historial; el auxiliar o el supervisor lo envían o cambian su estado.
/// CDU-24: ya enviado a Almacén, se consulta su seguimiento (lotes remitidos y vales que se pueden canjear).
/// </summary>
[Authorize(Roles = RolesWeb.Requerimientos)]
public sealed class RequerimientoModel(FarmaciaApiClient api) : PaginaFarmacia
{
    private const string Ruta = "api/requerimientos";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool Seguimiento { get; set; }

    [BindProperty]
    public FormularioEstadoRequerimiento Formulario { get; set; } = new();

    public SeguimientoResurtido? SeguimientoAlmacen { get; private set; }

    public bool PuedeConsultarSeguimiento => Detalle is { ModuloDestino: "ALM", FolioExterno.Length: > 0 };

    public Requerimiento? Detalle { get; private set; }

    public List<SelectListItem> Estados { get; } = CatalogoService.Opciones(EstadoRequerimiento.Asignables);

    public bool PuedeGestionar => PuedeHacer(RolesWeb.GestionarRequerimientos)
                                  && Detalle is not null && !EstadoRequerimiento.Finales.Contains(Detalle.Estado);

    public bool PuedeEnviar => PuedeGestionar && Detalle?.Estado == EstadoRequerimiento.Pendiente;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return RedirectToPage("/Abasto/Requerimientos");
        }

        await CargarAsync(cancelacion);
        if (Seguimiento && PuedeConsultarSeguimiento)
        {
            var seguimiento = await api.GetAsync<SeguimientoResurtido>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/seguimiento-almacen", cancelacion);
            if (Correcto(seguimiento))
            {
                SeguimientoAlmacen = seguimiento.Datos;
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostEstadoAsync(CancellationToken cancelacion)
    {
        if (!PuedeHacer(RolesWeb.GestionarRequerimientos) || string.IsNullOrWhiteSpace(Folio))
        {
            return Forbid();
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PutAsync<Requerimiento>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/estado", "requerimiento", new
        {
            estado = Formulario.Estado,
            personalUuid = PersonalUuid,
            observaciones = Formulario.Observaciones
        }, cancelacion);

        return await TerminarAsync(resultado, $"Estado cambiado a {Formato.Texto(Formulario.Estado).ToLowerInvariant()}.", cancelacion);
    }

    public async Task<IActionResult> OnPostEnviarAsync(CancellationToken cancelacion)
    {
        if (!PuedeHacer(RolesWeb.GestionarRequerimientos) || string.IsNullOrWhiteSpace(Folio))
        {
            return Forbid();
        }

        var resultado = await api.PostAsync<Requerimiento>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/envio", "requerimiento",
            new { personalUuid = PersonalUuid }, cancelacion);

        var mensaje = resultado.Datos?.FolioExterno is { Length: > 0 } externo
            ? $"Requerimiento enviado. Folio en el módulo destino: {externo}."
            : "Requerimiento enviado.";
        return await TerminarAsync(resultado, mensaje, cancelacion);
    }

    private async Task<IActionResult> TerminarAsync(ResultadoApi<Requerimiento> resultado, string mensaje, CancellationToken cancelacion)
    {
        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = mensaje;
        return RedirectToPage(new { folio = Folio });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        var resultado = await api.GetAsync<Requerimiento>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio!)}", cancelacion);
        if (Correcto(resultado))
        {
            Detalle = resultado.Datos;
        }
    }
}

public sealed class FormularioEstadoRequerimiento
{
    [Required(ErrorMessage = "Elige el nuevo estado.")]
    [Display(Name = "Nuevo estado")]
    public string? Estado { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
