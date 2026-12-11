using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Hospitalizacion;

/// <summary>
/// CDU-27: despachos de medios de contraste (Imagenología) y hemoderivados industriales (Banco de Sangre). Los módulos
/// los piden por FAR-8; aquí Farmacia los consulta, los registra si llegan por otra vía y confirma la salida.
/// </summary>
[Authorize(Roles = RolesWeb.DespachosEspecializados)]
public sealed class DespachosEspecializadosModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    private const string Ruta = "api/despachos-especializados";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioDespachoEspecializado Solicitud { get; set; } = new();

    [BindProperty]
    public string? RecibidoPor { get; set; }

    public DespachoEspecializado? Despacho { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public static List<SelectListItem> Modulos => [new("Imagenología (IMG)", "IMG"), new("Banco de Sangre (BS)", "BS")];

    public static List<SelectListItem> TiposInsumo => [new("Medio de contraste", "MEDIO_CONTRASTE"), new("Hemoderivado industrial", "HEMODERIVADO_INDUSTRIAL")];

    public static List<SelectListItem> Prioridades => CatalogoService.Opciones(["NORMAL", "ALTA", "STAT"]);

    public bool PuedeDespachar => Despacho is not null && Despacho.Estado is not ("DESPACHADO" or "RECIBIDO" or "CANCELADO" or "RECHAZADO");

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public async Task<IActionResult> OnPostSolicitarAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido(nameof(Solicitud)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var s = Solicitud;
        var resultado = await api.PostAsync<DespachoEspecializado>(Ruta, "despachoEspecializado", new
        {
            moduloOrigen = s.ModuloOrigen,
            folioReferencia = s.FolioReferencia,
            pacienteUuid = s.PacienteUuid,
            personalUuid = PersonalUuid,
            tipoInsumo = s.TipoInsumo,
            prioridad = s.Prioridad,
            claveMedicamento = s.ClaveMedicamento,
            cantidadSolicitada = s.CantidadSolicitada,
            funcionRenalValidada = s.TipoInsumo == "MEDIO_CONTRASTE" ? s.FuncionRenalValidada : (bool?)null,
            motivo = s.Motivo
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = $"Despacho {resultado.Datos!.FolioDespacho} registrado: {Formato.Texto(resultado.Datos.Estado).ToLowerInvariant()}.";
        return RedirectToPage(new { folio = resultado.Datos.FolioDespacho });
    }

    public async Task<IActionResult> OnPostDespacharAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return RedirectToPage();
        }

        var resultado = await api.PostAsync<ConfirmarSalidaDespachoResultado>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/despachar",
            "despachoEspecializado", new { recibidoPor = RecibidoPor }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = $"Salida confirmada: {Formato.Texto(resultado.Datos!.Estado).ToLowerInvariant()}.";
        return RedirectToPage(new { folio = Folio });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var despacho = await api.GetAsync<DespachoEspecializado>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
        if (Correcto(despacho))
        {
            Despacho = despacho.Datos;
        }
    }
}

public sealed class FormularioDespachoEspecializado
{
    [Required(ErrorMessage = "Elige el módulo que lo pide.")]
    [Display(Name = "Módulo")]
    public string? ModuloOrigen { get; set; } = "IMG";

    [Required(ErrorMessage = "Escribe el folio del módulo que lo pide.")]
    [StringLength(50)]
    [Display(Name = "Folio del módulo")]
    public string? FolioReferencia { get; set; }

    [Required(ErrorMessage = "Escribe el UUID del paciente.")]
    [StringLength(100)]
    [Display(Name = "Paciente (UUID)")]
    public string? PacienteUuid { get; set; }

    [Required]
    [Display(Name = "Tipo de insumo")]
    public string TipoInsumo { get; set; } = "MEDIO_CONTRASTE";

    [Display(Name = "Prioridad")]
    public string? Prioridad { get; set; } = "NORMAL";

    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe la cantidad.")]
    [Range(1, 10000, ErrorMessage = "La cantidad debe ser mayor que cero.")]
    [Display(Name = "Cantidad")]
    public int? CantidadSolicitada { get; set; }

    [Display(Name = "Función renal validada (medios de contraste)")]
    public bool FuncionRenalValidada { get; set; }

    [StringLength(500)]
    [Display(Name = "Motivo")]
    public string? Motivo { get; set; }
}
