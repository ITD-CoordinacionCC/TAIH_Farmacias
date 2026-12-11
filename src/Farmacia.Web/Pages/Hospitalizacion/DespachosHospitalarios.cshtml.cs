using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Hospitalizacion;

/// <summary>CDU-08: solicitud, seguimiento y despacho de Dosis Unitaria (SDU) y Kits Quirúrgicos (QX).</summary>
[Authorize(Roles = RolesWeb.DistribucionHospitalaria)]
public sealed class DespachosHospitalariosModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 4;

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioDespachoHospitalario Formulario { get; set; } = new();

    [BindProperty]
    public FormularioConfirmarDespacho Salida { get; set; } = new();

    public EstadoDespachoWeb? Despacho { get; private set; }
    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public List<SelectListItem> Modulos { get; } =
    [
        new("Piso Hospitalario (HOS)", "HOS"),
        new("Quirófano (QX)", "QX"),
        new("Urgencias (URG)", "URG")
    ];

    public List<SelectListItem> TiposDespacho { get; } =
    [
        new("Dosis unitaria (UNIDOSIS_SDU)", "UNIDOSIS_SDU"),
        new("Kit quirúrgico y anestesia (KIT_QUIRURGICO)", "KIT_QUIRURGICO")
    ];

    public bool PuedeDespachar => Despacho is { Estado: not "DESPACHADO" and not "CANCELADO" and not "RECHAZADO" };

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public async Task<IActionResult> OnPostSolicitarAsync(CancellationToken cancelacion)
    {
        var partidas = Formulario.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Agrega al menos un medicamento para la preparación.");
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var f = Formulario;
        var folioRef = string.IsNullOrWhiteSpace(f.FolioReferencia)
            ? $"DSP-WEB-{DateTime.Now:HHmmss}-{RandomNumberGenerator.GetHexString(4)}"
            : f.FolioReferencia.Trim();

        var res = await api.PostAsync<DespachoHospitalarioResultado>(
            "api/despachos-hospitalarios",
            "despachoHospitalario",
            new
            {
                moduloOrigen = f.ModuloOrigen,
                folioReferencia = folioRef,
                pacienteUuid = f.PacienteUuid.Trim(),
                personalUuid = PersonalUuid,
                tipoDespacho = f.TipoDespacho,
                camaOSala = f.CamaOSala.Trim(),
                prioridad = f.Prioridad,
                alergiasValidadasExpediente = f.AlergiasValidadas,
                partidas = partidas.Select(p => new
                {
                    claveMedicamento = p.ClaveMedicamento,
                    dosis = p.Dosis,
                    viaAdministracion = p.ViaAdministracion,
                    frecuenciaHoras = p.FrecuenciaHoras,
                    cantidadSolicitada = p.CantidadSolicitada!.Value
                })
            },
            cancelacion);

        if (!Correcto(res))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var d = res.Datos!;
        Exito = $"Orden {d.FolioDespacho} registrada en estado {Formato.Texto(d.Estado)}.";
        return RedirectToPage(new { folio = d.FolioDespacho });
    }

    public async Task<IActionResult> OnPostDespacharAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Primero busca el folio del despacho.");
            await CargarAsync(cancelacion);
            return Page();
        }

        var res = await api.PostAsync<ConfirmarSalidaDespachoResultado>(
            $"api/despachos-hospitalarios/{FarmaciaApiClient.Segmento(Folio)}/despachar",
            "despachoHospitalario",
            new
            {
                recibidoPor = string.IsNullOrWhiteSpace(Salida.RecibidoPor) ? PersonalUuid : Salida.RecibidoPor.Trim()
            },
            cancelacion);

        if (!Correcto(res))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        Exito = $"Salida física confirmada para {res.Datos!.FolioDespacho}. Estado: {Formato.Texto(res.Datos.Estado)}.";
        return RedirectToPage(new { folio = res.Datos.FolioDespacho });
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var res = await api.GetAsync<EstadoDespachoWeb>(
                $"api/despachos-hospitalarios/{FarmaciaApiClient.Segmento(Folio)}",
                cancelacion);
            if (Correcto(res))
            {
                Despacho = res.Datos;
            }
        }
    }
}

public sealed class FormularioConfirmarDespacho
{
    [Display(Name = "Recibido por (enfermería / sala)")]
    [StringLength(100)]
    public string? RecibidoPor { get; set; }
}

public sealed class FormularioDespachoHospitalario
{
    [Required]
    [Display(Name = "Servicio origen")]
    public string ModuloOrigen { get; set; } = "QX";

    [Required]
    [Display(Name = "Tipo de despacho")]
    public string TipoDespacho { get; set; } = "KIT_QUIRURGICO";

    [Required(ErrorMessage = "Indica la cama o sala quirúrgica.")]
    [Display(Name = "Cama o sala")]
    [StringLength(100)]
    public string CamaOSala { get; set; } = "SALA-02";

    [Required(ErrorMessage = "Escribe el UUID del paciente.")]
    [Display(Name = "Paciente (UUID)")]
    [StringLength(100)]
    public string PacienteUuid { get; set; } = string.Empty;

    [Display(Name = "Folio referencia (opcional)")]
    [StringLength(50)]
    public string? FolioReferencia { get; set; }

    [Display(Name = "Prioridad")]
    public string Prioridad { get; set; } = "NORMAL";

    [Display(Name = "Alergias validadas en expediente")]
    public bool AlergiasValidadas { get; set; } = true;

    public List<PartidaDespachoWeb> Partidas { get; set; } =
        Enumerable.Range(0, DespachosHospitalariosModel.Renglones).Select(_ => new PartidaDespachoWeb()).ToList();
}

public sealed class PartidaDespachoWeb
{
    public string? ClaveMedicamento { get; set; }
    public string? Dosis { get; set; } = "200 mg";
    public string? ViaAdministracion { get; set; } = "INTRAVENOSA";
    public int? FrecuenciaHoras { get; set; }

    [Range(1, 1000, ErrorMessage = "Cantidad mínima 1.")]
    public int? CantidadSolicitada { get; set; } = 1;
}
