using System.Security.Cryptography;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Pages.Dispensacion;

/// <summary>CDU-03: consulta y registro de entregas periódicas de recetas resurtibles hasta agotar existencias autorizadas.</summary>
[Authorize(Roles = RolesWeb.DispensacionVentanilla)]
public sealed class ResurtiblesModel(FarmaciaApiClient api) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    public ResurtibleDetalle? Resurtible { get; private set; }

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var resultado = await api.GetAsync<ResurtibleDetalle>(
            $"api/resurtibles/{FarmaciaApiClient.Segmento(Folio)}",
            cancelacion);
        if (Correcto(resultado))
        {
            Resurtible = resultado.Datos;
        }
    }

    public async Task<IActionResult> OnPostEntregarAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Indica el folio de la receta resurtible.");
            return Page();
        }

        var resultado = await api.PostAsync<EntregaResurtibleResultado>(
            $"api/resurtibles/{FarmaciaApiClient.Segmento(Folio)}/entregas",
            "entregaResurtible",
            new
            {
                auxiliarPersonalUuid = PersonalUuid,
                folioReferenciaEntrega = $"WEB-{DateTime.Now:yyMMddHHmmss}-{RandomNumberGenerator.GetHexString(4)}"
            },
            cancelacion);

        if (!Correcto(resultado))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        var d = resultado.Datos!;
        Exito = d.Agotada
            ? $"Entrega {d.EntregaNumero} de {d.EntregasAutorizadas} completada. Tratamiento agotado en su totalidad."
            : $"Entrega {d.EntregaNumero} de {d.EntregasAutorizadas} registrada. Restan {d.EntregasRestantes} surtimiento(s).";

        return RedirectToPage(new { folio = d.FolioReceta });
    }
}
