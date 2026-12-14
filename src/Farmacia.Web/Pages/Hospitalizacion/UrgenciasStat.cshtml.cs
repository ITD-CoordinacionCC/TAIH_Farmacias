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

/// <summary>CDU-07: suministro inmediato a Carro de Paro y Sala de Choque (STAT / Urgencias).</summary>
[Authorize(Roles = RolesWeb.DistribucionHospitalaria)]
public sealed class UrgenciasStatModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 4;

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public FormularioUrgente Formulario { get; set; } = new();

    [BindProperty]
    public FormularioConciliarUrgencia Conciliacion { get; set; } = new();

    public EstadoDespachoWeb? DespachoConsultado { get; private set; }
    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public List<SelectListItem> Modulos { get; } =
    [
        new("Urgencias (URG)", "URG"),
        new("Piso Hospitalario (HOS)", "HOS"),
        new("Quirófano (QX)", "QX")
    ];

    public List<SelectListItem> Prioridades { get; } =
    [
        new("Urgente (STAT)", "URGENTE"),
        new("Alta", "ALTA"),
        new("Normal", "NORMAL")
    ];

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarAsync(cancelacion);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        var partidas = Formulario.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Selecciona al menos un medicamento urgente.");
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var f = Formulario;
        var folioRef = string.IsNullOrWhiteSpace(f.FolioReferencia)
            ? $"URG-WEB-{DateTime.Now:HHmmss}-{RandomNumberGenerator.GetHexString(4)}"
            : f.FolioReferencia.Trim();

        var res = await api.PostAsync<SolicitudUrgenteResultado>("api/solicitudes-urgentes", "solicitudUrgente", new
        {
            moduloOrigen = f.ModuloOrigen,
            folioReferencia = folioRef,
            pacienteUuid = string.IsNullOrWhiteSpace(f.PacienteUuid) ? null : f.PacienteUuid.Trim(),
            personalUuid = PersonalUuid,
            ubicacionDestino = f.UbicacionDestino.Trim(),
            prioridad = f.Prioridad,
            motivo = string.IsNullOrWhiteSpace(f.Motivo) ? "Atención STAT / reposición Carro Rojo" : f.Motivo.Trim(),
            precintoId = f.PrecintoId?.Trim(),
            fechaAperturaPrecinto = string.IsNullOrWhiteSpace(f.PrecintoId) ? (DateTimeOffset?)null : DateTimeOffset.UtcNow,
            partidas = partidas.Select(p => new
            {
                claveMedicamento = p.ClaveMedicamento,
                cantidadSolicitada = p.CantidadSolicitada!.Value
            })
        }, cancelacion);

        if (!Correcto(res))
        {
            await CargarAsync(cancelacion);
            return Page();
        }

        var d = res.Datos!;
        Exito = $"Suministro urgente registrado con folio {d.FolioDespacho} · Estado: {Formato.Texto(d.Estado)}.";
        return RedirectToPage(new { folio = d.FolioDespacho });
    }

    public async Task<IActionResult> OnPostConciliarAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Consulta el folio urgente antes de conciliarlo.");
            await CargarAsync(cancelacion);
            return Page();
        }
        var res = await api.PostAsync<ConciliacionUrgenciaResultado>(
            $"api/urgencias/{FarmaciaApiClient.Segmento(Folio)}/conciliar",
            "conciliacionUrgencia",
            new
            {
                precintoId = Conciliacion.PrecintoId,
                observaciones = Conciliacion.Observaciones,
                fechaAperturaPrecinto = Conciliacion.FechaAperturaPrecinto.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(Conciliacion.FechaAperturaPrecinto.Value, DateTimeKind.Local)).ToUniversalTime()
                    : (DateTimeOffset?)null
            },
            cancelacion);
        if (!Correcto(res))
        {
            await CargarAsync(cancelacion);
            return Page();
        }
        Exito = $"La trazabilidad de {res.Datos!.FolioDespacho} quedó conciliada.";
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
                DespachoConsultado = res.Datos;
                Conciliacion.PrecintoId = res.Datos?.PrecintoId;
            }
        }
    }
}

public sealed class FormularioConciliarUrgencia
{
    [Display(Name = "Identificador del precinto abierto")]
    [StringLength(80)]
    public string? PrecintoId { get; set; }

    [DataType(DataType.DateTime)]
    [Display(Name = "Fecha y hora real de apertura del precinto")]
    public DateTime? FechaAperturaPrecinto { get; set; }

    [Display(Name = "Nota de conciliación (opcional)")]
    [StringLength(500)]
    public string? Observaciones { get; set; }
}

public sealed class FormularioUrgente
{
    [Required]
    [Display(Name = "Módulo solicitante")]
    public string ModuloOrigen { get; set; } = "URG";

    [Required]
    [Display(Name = "Prioridad")]
    public string Prioridad { get; set; } = "URGENTE";

    [Required(ErrorMessage = "Indica la sala o carro rojo destino.")]
    [Display(Name = "Ubicación destino")]
    [StringLength(100)]
    public string UbicacionDestino { get; set; } = "SALA_CHOQUE_URGENCIAS";

    [Display(Name = "Folio referencia (opcional)")]
    [StringLength(50)]
    public string? FolioReferencia { get; set; }

    [Display(Name = "Paciente (UUID, opcional en reposición de carro)")]
    [StringLength(100)]
    public string? PacienteUuid { get; set; }

    [Display(Name = "Motivo clínico")]
    [StringLength(200)]
    public string? Motivo { get; set; }

    [Display(Name = "Precinto abierto del carro (si está disponible)")]
    [StringLength(80)]
    public string? PrecintoId { get; set; }

    public List<PartidaUrgenteWeb> Partidas { get; set; } =
        Enumerable.Range(0, UrgenciasStatModel.Renglones).Select(_ => new PartidaUrgenteWeb()).ToList();
}

public sealed class PartidaUrgenteWeb
{
    public string? ClaveMedicamento { get; set; }

    [Range(1, 1000, ErrorMessage = "Cantidad mínima 1.")]
    public int? CantidadSolicitada { get; set; } = 1;
}
