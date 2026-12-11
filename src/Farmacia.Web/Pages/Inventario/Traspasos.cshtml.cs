using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>
/// CDU-31: traspasos entre Farmacia Central y los subalmacenes, consumo de carros rojos y botiquines con su reposición
/// automática, y caducidades próximas en los subalmacenes.
/// </summary>
[Authorize(Roles = RolesWeb.Traspasos)]
public sealed class TraspasosModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 5;
    private const string Ruta = "api/traspasos-internos";

    [BindProperty(SupportsGet = true)]
    public int Dias { get; set; } = 60;

    [BindProperty]
    public FormularioTraspaso Traspaso { get; set; } = new();

    [BindProperty]
    public FormularioConsumoCarro Consumo { get; set; } = new();

    public IReadOnlyList<AlertaCaducidadSubalmacen> Alertas { get; private set; } = [];

    public List<SelectListItem> Almacenes { get; private set; } = [];

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public IReadOnlyList<LoteSemaforo> Lotes { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public async Task<IActionResult> OnPostTraspasoAsync(CancellationToken cancelacion)
    {
        if (Traspaso.AlmacenOrigen is not null && Traspaso.AlmacenOrigen == Traspaso.AlmacenDestino)
        {
            ModelState.AddModelError(string.Empty, "El almacén de origen y el de destino deben ser distintos.");
        }

        if (!FormularioValido(nameof(Traspaso)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var t = Traspaso;
        var resultado = await api.PostAsync<Transferencia>(Ruta, "transferencia", new
        {
            claveMedicamento = t.ClaveMedicamento,
            numeroLote = t.NumeroLote,
            almacenOrigen = t.AlmacenOrigen,
            almacenDestino = t.AlmacenDestino,
            cantidad = t.Cantidad,
            referenciaUnica = Referencia("TRA"),
            personalUuid = PersonalUuid
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = $"Traspaso {resultado.Datos!.Folio}: {resultado.Datos.Cantidad} piezas de {t.AlmacenOrigen} a {t.AlmacenDestino}.";
        return RedirectToPage(new { dias = Dias });
    }

    public async Task<IActionResult> OnPostConsumoAsync(CancellationToken cancelacion)
    {
        var partidas = Consumo.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Agrega al menos un medicamento consumido.");
        }

        if (partidas.Any(p => p.Cantidad is null or < 1))
        {
            ModelState.AddModelError(string.Empty, "Cada medicamento consumido necesita su cantidad.");
        }

        if (!FormularioValido(nameof(Consumo)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<ReposicionCarro>($"{Ruta}/consumos-carro", "consumoCarro", new
        {
            almacenDestino = Consumo.AlmacenDestino,
            referenciaConsumo = Referencia("CON"),
            personalUuid = PersonalUuid,
            partidas = partidas.Select(p => new { claveMedicamento = p.ClaveMedicamento, cantidad = p.Cantidad })
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = $"Consumo {resultado.Datos!.FolioConsumo} registrado. Reposición {resultado.Datos.FolioReposicion}: {Formato.Texto(resultado.Datos.Estado).ToLowerInvariant()}.";
        return RedirectToPage(new { dias = Dias });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Almacenes = catalogo.OpcionesAlmacenes();
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        Lotes = await catalogo.LotesAsync(cancelacion);

        var alertas = await api.GetAsync<List<AlertaCaducidadSubalmacen>>(
            FarmaciaApiClient.Ruta($"{Ruta}/alertas-caducidad", ("dias", Math.Clamp(Dias, 1, 365).ToString())), cancelacion);
        if (Correcto(alertas))
        {
            Alertas = (alertas.Datos ?? []).OrderBy(a => a.DiasRestantes).ToList();
        }
    }

    // Referencia única para que un doble envío del formulario no repita el movimiento (la API es idempotente).
    private static string Referencia(string prefijo) =>
        $"FAR-WEB-{prefijo}-{DateTime.Now:yyMMddHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}";
}

public sealed class FormularioTraspaso
{
    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe el número de lote.")]
    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required(ErrorMessage = "Elige el almacén de origen.")]
    [Display(Name = "De")]
    public string? AlmacenOrigen { get; set; }

    [Required(ErrorMessage = "Elige el almacén de destino.")]
    [Display(Name = "A")]
    public string? AlmacenDestino { get; set; }

    [Required(ErrorMessage = "Escribe la cantidad.")]
    [Range(1, 100000, ErrorMessage = "La cantidad debe ser mayor que cero.")]
    [Display(Name = "Cantidad")]
    public int? Cantidad { get; set; }
}

public sealed class FormularioConsumoCarro
{
    [Required(ErrorMessage = "Elige el subalmacén del carro o botiquín.")]
    [Display(Name = "Subalmacén")]
    public string? AlmacenDestino { get; set; }

    public List<PartidaConsumo> Partidas { get; set; } =
        Enumerable.Range(0, TraspasosModel.Renglones).Select(_ => new PartidaConsumo()).ToList();
}

public sealed class PartidaConsumo
{
    public string? ClaveMedicamento { get; set; }

    [Range(1, 100000, ErrorMessage = "La cantidad consumida debe ser mayor que cero.")]
    public int? Cantidad { get; set; }
}
