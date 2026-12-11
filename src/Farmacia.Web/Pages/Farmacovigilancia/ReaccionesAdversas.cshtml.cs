using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Farmacovigilancia;

/// <summary>CDU-14: registro de sospechas de reacción adversa (SRAM), consulta (FAR-12) y evaluación del farmacéutico.</summary>
[Authorize(Roles = RolesWeb.ReaccionesAdversas)]
public sealed class ReaccionesAdversasModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    private const string Ruta = "api/reacciones-adversas";

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioSram Registro { get; set; } = new();

    [BindProperty]
    public FormularioEvaluacionSram Evaluacion { get; set; } = new();

    public ReaccionAdversa? Sram { get; private set; }

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public List<SelectListItem> Gravedades { get; } = CatalogoService.Opciones(GravedadReaccionAdversa.ValoresApi);

    public List<SelectListItem> Causalidades { get; } = CatalogoService.Opciones(typeof(CausalidadReaccionAdversa));

    public bool PuedeEvaluar => Sram?.Estado is EstadoReaccionAdversa.EnEvaluacion or EstadoReaccionAdversa.Sospecha or EstadoReaccionAdversa.EnRevision;

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var resultado = await api.GetAsync<ReaccionAdversa>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
            if (Correcto(resultado))
            {
                Sram = resultado.Datos;
            }
        }
    }

    public async Task<IActionResult> OnPostRegistrarAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido(nameof(Registro)))
        {
            Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
            return Page();
        }

        var r = Registro;
        var resultado = await api.PostAsync<ReaccionAdversa>(Ruta, "reaccionAdversa", new
        {
            moduloOrigen = "FAR",
            folioReferencia = NuevoFolioReferencia(),
            pacienteUuid = r.PacienteUuid,
            personalUuid = PersonalUuid,
            claveMedicamento = r.ClaveMedicamento,
            numeroLote = r.NumeroLote,
            gravedad = r.Gravedad,
            descripcionClinica = r.DescripcionClinica,
            fechaIncidente = r.FechaIncidente,
            desenlace = r.Desenlace
        }, cancelacion);

        if (!Correcto(resultado))
        {
            Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
            return Page();
        }

        Exito = $"SRAM registrada con el folio {resultado.Datos!.FolioSram}.";
        return RedirectToPage(new { folio = resultado.Datos.FolioSram });
    }

    public async Task<IActionResult> OnPostEvaluarAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio) || !FormularioValido(nameof(Evaluacion)))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PutAsync<ReaccionAdversa>($"{Ruta}/{FarmaciaApiClient.Segmento(Folio)}/evaluacion", "evaluacionSram", new
        {
            estado = Evaluacion.Estado,
            causalidad = Evaluacion.Causalidad,
            personalUuid = PersonalUuid,
            observaciones = Evaluacion.Observaciones
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await OnGetAsync(cancelacion);
            return Page();
        }

        Exito = $"SRAM {Formato.Texto(resultado.Datos!.Estado).ToLowerInvariant()}.";
        return RedirectToPage(new { folio = Folio });
    }

    // Folio de la notificación hecha desde la propia Farmacia (máximo 30 caracteres, empieza con FAR-).
    private static string NuevoFolioReferencia() =>
        $"FAR-WEB-{DateTime.Now:yyMMddHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}";
}

public sealed class FormularioSram
{
    [Required(ErrorMessage = "Escribe el UUID del paciente.")]
    [StringLength(100)]
    [Display(Name = "Paciente (UUID)")]
    public string? PacienteUuid { get; set; }

    [Required(ErrorMessage = "Elige el medicamento sospechoso.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required(ErrorMessage = "Elige la gravedad.")]
    [Display(Name = "Gravedad")]
    public string? Gravedad { get; set; }

    [Required(ErrorMessage = "Describe las manifestaciones clínicas.")]
    [StringLength(2000)]
    [Display(Name = "Manifestaciones clínicas")]
    public string? DescripcionClinica { get; set; }

    [Display(Name = "Fecha del incidente")]
    public DateTime? FechaIncidente { get; set; }

    [StringLength(500)]
    [Display(Name = "Desenlace")]
    public string? Desenlace { get; set; }
}

public sealed class FormularioEvaluacionSram
{
    [Required(ErrorMessage = "Elige si confirmas o descartas la SRAM.")]
    public string? Estado { get; set; }

    [Display(Name = "Causalidad (OMS-UMC)")]
    public string? Causalidad { get; set; }

    [StringLength(1000)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
