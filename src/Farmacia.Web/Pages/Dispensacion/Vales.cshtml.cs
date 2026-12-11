using System.ComponentModel.DataAnnotations;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Pages.Dispensacion;

/// <summary>CDU-05 y CDU-06: consulta de vales por desabasto (folio o código de barras) y canje contra inventario PEPS.</summary>
[Authorize(Roles = RolesWeb.DispensacionVentanilla)]
public sealed class ValesModel(FarmaciaApiClient api) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioCanjeVale Canje { get; set; } = new();

    public ValeDetalleWeb? Vale { get; private set; }

    public bool PuedeCanjear => Vale is { Estado: EstadoVale.Pendiente, Vencido: false };

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var resultado = await api.GetAsync<ValeDetalleWeb>($"api/vales/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
        if (Correcto(resultado))
        {
            Vale = resultado.Datos;
            Canje.CantidadAEntregar ??= Vale?.CantidadPendiente;
        }
    }

    public async Task<IActionResult> OnPostCanjearAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Primero busca el vale que deseas canjear.");
            return Page();
        }

        if (!FormularioValido(nameof(Canje)))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<CanjeValeResultado>(
            $"api/vales/{FarmaciaApiClient.Segmento(Folio)}/canjear",
            "canjeVale",
            new
            {
                cantidadAEntregar = Canje.CantidadAEntregar,
                personalUuid = PersonalUuid
            },
            cancelacion);

        if (!Correcto(resultado))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        var d = resultado.Datos!;
        Exito = d.CantidadRestantePendiente == 0
            ? $"Vale {d.FolioVale} canjeado por completo ({d.CantidadEntregada} pzas). Receta {d.FolioReceta}: {Formato.Texto(d.EstadoReceta)}."
            : $"Canje parcial aplicado en {d.FolioVale}: {d.CantidadEntregada} pzas entregadas; quedan {d.CantidadRestantePendiente} pendientes.";

        return RedirectToPage(new { folio = d.FolioVale });
    }
}

public sealed class FormularioCanjeVale
{
    [Range(1, 5000, ErrorMessage = "La cantidad a entregar debe ser mayor a cero.")]
    [Display(Name = "Cantidad a entregar")]
    public int? CantidadAEntregar { get; set; }
}
