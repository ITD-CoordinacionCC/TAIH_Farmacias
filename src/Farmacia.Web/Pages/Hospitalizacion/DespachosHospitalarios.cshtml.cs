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

    [BindProperty]
    public FormularioCancelarSnapshot Cancelacion { get; set; } = new();

    [BindProperty]
    public FormularioConciliarKit ConciliacionKit { get; set; } = new();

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
        if (Formulario.TipoDespacho == "KIT_QUIRURGICO" && string.IsNullOrWhiteSpace(Formulario.TipoIntervencion))
            ModelState.AddModelError("Formulario.TipoIntervencion", "Indica la intervención programada para el kit.");
        if (Formulario.TipoDespacho == "KIT_QUIRURGICO" && string.IsNullOrWhiteSpace(Formulario.AnestesiologoUuid))
            ModelState.AddModelError("Formulario.AnestesiologoUuid", "Indica el anestesiólogo asignado al kit.");
        if (Formulario.TipoDespacho == "UNIDOSIS_SDU" && partidas.Any(p => string.IsNullOrWhiteSpace(p.OrdenUuid)))
            ModelState.AddModelError(string.Empty, "Cada partida activa de SDU debe corresponder a una orden médica identificable.");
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
        var ventanaInicioUtc = DateTimeOffset.UtcNow;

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
                ventanaInicioUtc = f.TipoDespacho == "UNIDOSIS_SDU" ? ventanaInicioUtc : (DateTimeOffset?)null,
                ventanaFinUtc = f.TipoDespacho == "UNIDOSIS_SDU" ? ventanaInicioUtc.AddHours(24) : (DateTimeOffset?)null,
                versionOrdenes = f.TipoDespacho == "UNIDOSIS_SDU" ? RandomNumberGenerator.GetHexString(12) : null,
                tipoIntervencion = f.TipoIntervencion,
                anestesiologoUuid = f.AnestesiologoUuid,
                partidas = partidas.Select(p => new
                {
                    ordenUuid = p.OrdenUuid,
                    claveMedicamento = p.ClaveMedicamento,
                    dosis = p.Dosis,
                    viaAdministracion = p.ViaAdministracion,
                    frecuenciaHoras = p.FrecuenciaHoras,
                    cantidadSolicitada = p.CantidadSolicitada!.Value,
                    suspendida = p.Suspendida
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

    public async Task<IActionResult> OnPostCancelarSnapshotAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Consulta el lote SDU antes de reemplazar sus órdenes.");
            await CargarAsync(cancelacion);
            return Page();
        }
        var res = await api.PostAsync<ConfirmarSalidaDespachoResultado>(
            $"api/despachos-hospitalarios/{FarmaciaApiClient.Segmento(Folio)}/cancelar-snapshot",
            "despachoHospitalario",
            new { motivo = string.IsNullOrWhiteSpace(Cancelacion.Motivo) ? "Actualización de órdenes médicas" : Cancelacion.Motivo.Trim() },
            cancelacion);
        if (!Correcto(res))
        {
            await CargarAsync(cancelacion);
            return Page();
        }
        Exito = $"Lote {Folio} cancelado y sus reservas liberadas. Envía el nuevo snapshot vigente para preparar el lote actualizado.";
        return RedirectToPage(new { folio = Folio });
    }

    public async Task<IActionResult> OnPostConciliarKitAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Consulta el folio del kit antes de conciliar el consumo.");
            await CargarAsync(cancelacion);
            return Page();
        }
        if (!FormularioValido(nameof(ConciliacionKit)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }
        var res = await api.PostAsync<ConciliarConsumoKitResultado>(
            $"api/despachos-hospitalarios/{FarmaciaApiClient.Segmento(Folio)}/conciliar-consumo",
            "conciliacionKit",
            new
            {
                hojaConsumoReferencia = ConciliacionKit.HojaConsumoReferencia,
                partidas = ConciliacionKit.Partidas.Select(x => new { claveMedicamento = x.ClaveMedicamento, cantidadConsumida = x.CantidadConsumida })
            },
            cancelacion);
        if (!Correcto(res))
        {
            await CargarAsync(cancelacion);
            return Page();
        }
        Exito = $"Consumo real conciliado para el kit {res.Datos!.FolioDespacho}.";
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
                ConciliacionKit.Partidas = (res.Datos?.Partidas ?? [])
                    .Where(p => p.EsControlado)
                    .GroupBy(p => p.ClaveMedicamento, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new PartidaConsumoKitWeb { ClaveMedicamento = g.Key, CantidadAsignada = g.Sum(x => x.Cantidad) })
                    .ToList();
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

public sealed class FormularioCancelarSnapshot
{
    [Display(Name = "Motivo del reemplazo")]
    [StringLength(200)]
    public string? Motivo { get; set; }
}

public sealed class FormularioConciliarKit
{
    [Required(ErrorMessage = "Indica el folio de la hoja de consumo transoperatorio.")]
    [StringLength(100)]
    [Display(Name = "Folio de hoja de consumo real")]
    public string HojaConsumoReferencia { get; set; } = string.Empty;

    public List<PartidaConsumoKitWeb> Partidas { get; set; } = [];
}

public sealed class PartidaConsumoKitWeb
{
    public string ClaveMedicamento { get; set; } = string.Empty;
    public int CantidadAsignada { get; set; }

    [Range(0, 10000, ErrorMessage = "La cantidad consumida no puede ser negativa.")]
    [Display(Name = "Cantidad usada")]
    public int CantidadConsumida { get; set; }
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

    [Display(Name = "Tipo de intervención programada")]
    [StringLength(100)]
    public string? TipoIntervencion { get; set; }

    [Display(Name = "UUID del anestesiólogo responsable")]
    [StringLength(100)]
    public string? AnestesiologoUuid { get; set; }

    public List<PartidaDespachoWeb> Partidas { get; set; } =
        Enumerable.Range(0, DespachosHospitalariosModel.Renglones).Select(_ => new PartidaDespachoWeb()).ToList();
}

public sealed class PartidaDespachoWeb
{
    [Display(Name = "UUID de orden médica")]
    [StringLength(100)]
    public string? OrdenUuid { get; set; }

    [Display(Name = "Suspendida")]
    public bool Suspendida { get; set; }

    public string? ClaveMedicamento { get; set; }
    public string? Dosis { get; set; } = "200 mg";
    public string? ViaAdministracion { get; set; } = "INTRAVENOSA";
    public int? FrecuenciaHoras { get; set; }

    [Range(1, 1000, ErrorMessage = "Cantidad mínima 1.")]
    public int? CantidadSolicitada { get; set; } = 1;
}
