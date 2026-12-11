using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Abasto;

/// <summary>CDU-26: recepción técnica de los lotes que surte Almacén (empaque, registro sanitario, caducidad y temperatura).</summary>
[Authorize(Roles = RolesWeb.RecepcionLotes)]
public sealed class RecepcionLotesModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 5;
    private const string Ruta = "api/recepciones-lotes";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioRecepcion Formulario { get; set; } = new();

    public RecepcionLotes? Recepcion { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var resultado = await api.GetAsync<RecepcionLotes>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
            if (Correcto(resultado))
            {
                Recepcion = resultado.Datos;
            }
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        var partidas = Formulario.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Agrega al menos una partida.");
        }

        foreach (var p in partidas.Where(p => string.IsNullOrWhiteSpace(p.NumeroLote) || p.FechaCaducidad is null || p.Cantidad is null or < 1))
        {
            ModelState.AddModelError(string.Empty, $"La partida de {p.ClaveMedicamento} necesita lote, caducidad y cantidad.");
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<RecepcionLotes>(Ruta, "recepcionLotes", new
        {
            folioSolicitud = Formulario.FolioSolicitud,
            folioSalida = Formulario.FolioSalida,
            personalUuid = PersonalUuid,
            partidas = partidas.Select(p => new
            {
                claveMedicamento = p.ClaveMedicamento,
                numeroLote = p.NumeroLote,
                fechaCaducidad = p.FechaCaducidad,
                fechaFabricacion = p.FechaFabricacion,
                cantidad = p.Cantidad,
                empaqueIntegro = p.EmpaqueIntegro,
                registroSanitarioVigente = p.RegistroSanitarioVigente,
                temperaturaArriboC = p.TemperaturaArriboC
            })
        }, cancelacion);

        if (!Correcto(resultado))
        {
            Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
            return Page();
        }

        var r = resultado.Datos!;
        Exito = $"Recepción {r.FolioRecepcion}: {Formato.Texto(r.Estado).ToLowerInvariant()}.";
        return RedirectToPage(new { folio = r.FolioRecepcion });
    }
}

public sealed class FormularioRecepcion
{
    [Required(ErrorMessage = "Escribe el folio de la solicitud a Almacén.")]
    [StringLength(40)]
    [Display(Name = "Folio de la solicitud")]
    public string? FolioSolicitud { get; set; }

    [Required(ErrorMessage = "Escribe el folio de salida de Almacén.")]
    [StringLength(40)]
    [Display(Name = "Folio de salida de Almacén")]
    public string? FolioSalida { get; set; }

    public List<PartidaRecepcion> Partidas { get; set; } =
        Enumerable.Range(0, RecepcionLotesModel.Renglones).Select(_ => new PartidaRecepcion()).ToList();
}

public sealed class PartidaRecepcion
{
    public string? ClaveMedicamento { get; set; }

    [StringLength(80)]
    public string? NumeroLote { get; set; }

    public DateOnly? FechaCaducidad { get; set; }

    public DateOnly? FechaFabricacion { get; set; }

    [Range(1, 100000, ErrorMessage = "La cantidad debe ser mayor que cero.")]
    public int? Cantidad { get; set; }

    public bool EmpaqueIntegro { get; set; } = true;

    public bool RegistroSanitarioVigente { get; set; } = true;

    [Range(-40, 60, ErrorMessage = "La temperatura de arribo debe estar entre -40 y 60 °C.")]
    public decimal? TemperaturaArriboC { get; set; }
}
