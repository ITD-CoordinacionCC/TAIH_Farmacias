using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Abasto;

/// <summary>CDU-22: lo que Farmacia envía a otros módulos (kits, despachos, devoluciones) hasta su acuse de recibo.</summary>
[Authorize(Roles = RolesWeb.BitacoraEnvios)]
public sealed class BitacoraEnviosModel(FarmaciaApiClient api) : PaginaFarmacia
{
    private const string Ruta = "api/bitacora-envios";

    public const string Pendiente = "PENDIENTE";
    public const string EnTransito = "EN_TRANSITO";
    public const string Entregado = "ENTREGADO";

    [BindProperty(SupportsGet = true)]
    public string? Estado { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioMovimientoEnvio Movimiento { get; set; } = new();

    public IReadOnlyList<EnvioIntermodular> Envios { get; private set; } = [];

    public EnvioIntermodular? Detalle { get; private set; }

    public List<SelectListItem> Estados { get; } = CatalogoService.Opciones([Pendiente, EnTransito, Entregado]);

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public Task<IActionResult> OnPostTransitoAsync(CancellationToken cancelacion) =>
        MoverAsync("transito", "El envío quedó en tránsito.", cancelacion);

    public Task<IActionResult> OnPostAcuseAsync(CancellationToken cancelacion) =>
        MoverAsync("acuse", "Se registró el acuse de recibo.", cancelacion);

    private async Task<IActionResult> MoverAsync(string accion, string mensaje, CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio) || !FormularioValido(nameof(Movimiento)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<EnvioIntermodular>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/{accion}", "envio", new
        {
            usuario = string.IsNullOrWhiteSpace(Movimiento.Usuario) ? User.Identity?.Name : Movimiento.Usuario,
            observaciones = Movimiento.Observaciones
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = mensaje;
        return RedirectToPage(new { estado = Estado, folio = Folio });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        var envios = await api.GetAsync<List<EnvioIntermodular>>(FarmaciaApiClient.Ruta(Ruta, ("estado", Estado)), cancelacion);
        if (Correcto(envios))
        {
            Envios = envios.Datos ?? [];
        }

        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var detalle = await api.GetAsync<EnvioIntermodular>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
            if (Correcto(detalle))
            {
                Detalle = detalle.Datos;
            }
        }
    }
}

public sealed class FormularioMovimientoEnvio
{
    [StringLength(100)]
    [Display(Name = "Quién entrega o recibe")]
    public string? Usuario { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
