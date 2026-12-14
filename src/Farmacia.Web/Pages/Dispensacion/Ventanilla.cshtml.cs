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

namespace Farmacia.Web.Pages.Dispensacion;

/// <summary>CDU-02 y CDU-04: consulta rápida de existencias, recepción de receta PEPS y entrega física en ventanilla.</summary>
[Authorize(Roles = RolesWeb.DispensacionVentanilla)]
public sealed class VentanillaModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 4;

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ClaveExistencia { get; set; }

    [BindProperty]
    public FormularioRecetaManual NuevaReceta { get; set; } = new();

    [BindProperty]
    public FormularioEntregaVentanilla Entrega { get; set; } = new();

    [TempData]
    public string? AlertasReceta { get; set; }

    public RecetaDetalle? Receta { get; private set; }
    public ExistenciaRapida? Existencia { get; private set; }
    public List<SelectListItem> Medicamentos { get; private set; } = [];
    public IReadOnlyList<string> ListaAlertas { get; private set; } = [];

    public List<SelectListItem> ModulosOrigen { get; } =
    [
        new("Consulta Externa (CE)", "CE"),
        new("Urgencias (URG)", "URG"),
        new("Piso Hospitalario (HOS)", "HOS"),
        new("Quirófano (QX)", "QX"),
        new("Farmacia (FAR)", "FAR")
    ];

    public List<SelectListItem> TiposReceta { get; } =
    [
        new("Ordinaria (vigencia 72 h)", "ORDINARIA"),
        new("Resurtible (crónicos, 2 a 6 entregas)", "RESURTIBLE")
    ];

    public bool PuedeEntregar => Receta?.Estado is EstadoReceta.ListaParaRecoger or EstadoReceta.ParcialConVale;

    public async Task OnGetAsync(string? pacienteUuid, CancellationToken cancelacion)
    {
        if (!string.IsNullOrWhiteSpace(pacienteUuid) && string.IsNullOrWhiteSpace(NuevaReceta.PacienteUuid))
        {
            NuevaReceta.PacienteUuid = pacienteUuid.Trim();
        }

        if (!string.IsNullOrWhiteSpace(AlertasReceta))
        {
            ListaAlertas = AlertasReceta.Split("||", StringSplitOptions.RemoveEmptyEntries);
        }

        await CargarListasYConsultasAsync(cancelacion);
    }

    public async Task<IActionResult> OnPostEntregarAsync(CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            Errores.Add("Primero consulta una receta por folio para entregar.");
            await CargarListasYConsultasAsync(cancelacion);
            return Page();
        }

        var resultado = await api.PostAsync<EntregaRecetaResultado>(
            $"api/recetas/{FarmaciaApiClient.Segmento(Folio)}/entregar",
            "entregaReceta",
            new
            {
                auxiliarPersonalUuid = PersonalUuid,
                observaciones = string.IsNullOrWhiteSpace(Entrega.Observaciones) ? null : Entrega.Observaciones.Trim(),
                pacienteUuidConfirmado = Entrega.PacienteUuidConfirmado?.Trim(),
                identidadConfirmada = Entrega.IdentidadConfirmada
            },
            cancelacion);

        if (!Correcto(resultado))
        {
            await CargarListasYConsultasAsync(cancelacion);
            return Page();
        }

        var d = resultado.Datos!;
        Exito = $"Entrega confirmada para {d.FolioReceta}: {d.PiezasEntregadas} piezas entregadas. Estado actual: {Formato.Texto(d.EstadoReceta)}.";
        return RedirectToPage(new { folio = d.FolioReceta });
    }

    public async Task<IActionResult> OnPostRegistrarAsync(CancellationToken cancelacion)
    {
        var partidas = NuevaReceta.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Agrega al menos un medicamento a la receta.");
        }

        if (!FormularioValido(nameof(NuevaReceta)))
        {
            await CargarListasYConsultasAsync(cancelacion);
            return Page();
        }

        var n = NuevaReceta;
        var folioRef = string.IsNullOrWhiteSpace(n.FolioReferencia)
            ? $"FAR-WEB-{DateTime.Now:HHmmss}-{RandomNumberGenerator.GetHexString(4)}"
            : n.FolioReferencia.Trim();

        var resultado = await api.PostAsync<RecibirRecetaResultado>("api/recetas", "receta", new
        {
            moduloOrigen = n.ModuloOrigen,
            folioReferencia = folioRef,
            pacienteUuid = n.PacienteUuid.Trim(),
            medicoPersonalUuid = n.MedicoPersonalUuid.Trim(),
            cedulaMedico = n.CedulaMedico.Trim(),
            cedulaTrabajoSocial = string.IsNullOrWhiteSpace(n.CedulaTrabajoSocial) ? null : n.CedulaTrabajoSocial.Trim(),
            nssCurp = (string?)null,
            tipoReceta = n.TipoReceta,
            entregasAutorizadas = n.TipoReceta == "RESURTIBLE" ? (n.EntregasAutorizadas ?? 3) : (int?)null,
            alergiasValidadasExpediente = n.AlergiasValidadas,
            fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
            partidas = partidas.Select(p => new
            {
                claveMedicamento = p.ClaveMedicamento,
                dosis = p.Dosis!.Trim(),
                viaAdministracion = p.ViaAdministracion!.Trim().ToUpperInvariant(),
                frecuenciaHoras = p.FrecuenciaHoras,
                duracionDias = p.DuracionDias,
                cantidadSolicitada = p.CantidadSolicitada!.Value
            })
        }, cancelacion);

        if (!Correcto(resultado))
        {
            await CargarListasYConsultasAsync(cancelacion);
            return Page();
        }

        var rec = resultado.Datos!;
        if (rec.ObservacionesClinicas.Count > 0)
        {
            AlertasReceta = string.Join("||", rec.ObservacionesClinicas);
        }

        Exito = rec.FoliosVales.Count > 0
            ? $"Receta {rec.FolioReceta} recibida ({Formato.Texto(rec.Estado)}). Se emitieron {rec.FoliosVales.Count} vale(s) por desabasto."
            : $"Receta {rec.FolioReceta} alistada por PEPS ({Formato.Texto(rec.Estado)}).";

        return RedirectToPage(new { folio = rec.FolioReceta });
    }

    private async Task CargarListasYConsultasAsync(CancellationToken cancelacion)
    {
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);

        if (!string.IsNullOrWhiteSpace(Folio))
        {
            var resReceta = await api.GetAsync<RecetaDetalle>($"api/recetas/{FarmaciaApiClient.Segmento(Folio)}", cancelacion);
            if (Correcto(resReceta))
            {
                Receta = resReceta.Datos;
            }
        }

        if (!string.IsNullOrWhiteSpace(ClaveExistencia))
        {
            var resStock = await api.GetAsync<ExistenciaRapida>(
                FarmaciaApiClient.Ruta("api/existencias", ("claveMedicamento", ClaveExistencia)),
                cancelacion);
            if (Correcto(resStock))
            {
                Existencia = resStock.Datos;
            }
        }
    }
}

public sealed class FormularioEntregaVentanilla
{
    [Display(Name = "UUID del paciente identificado")]
    [StringLength(100)]
    public string? PacienteUuidConfirmado { get; set; }

    [Display(Name = "Confirmé la identidad del paciente contra su identificación")]
    public bool IdentidadConfirmada { get; set; }

    [Display(Name = "Observaciones de entrega (opcional)")]
    [StringLength(200)]
    public string? Observaciones { get; set; }
}

public sealed class FormularioRecetaManual
{
    [Required]
    [Display(Name = "Módulo origen")]
    public string ModuloOrigen { get; set; } = "CE";

    [Display(Name = "Folio referencia externo (opcional)")]
    [StringLength(50)]
    public string? FolioReferencia { get; set; }

    [Required(ErrorMessage = "Escribe el UUID del paciente.")]
    [Display(Name = "Paciente (UUID)")]
    [StringLength(100)]
    public string PacienteUuid { get; set; } = string.Empty;

    [Required(ErrorMessage = "Escribe la cédula profesional del médico.")]
    [Display(Name = "Cédula del médico")]
    [StringLength(50)]
    public string CedulaMedico { get; set; } = string.Empty;

    [Required(ErrorMessage = "Escribe el UUID del médico para validar su cédula con Trabajo Social.")]
    [Display(Name = "Médico (UUID de Trabajo Social)")]
    [StringLength(100)]
    public string MedicoPersonalUuid { get; set; } = string.Empty;

    [Display(Name = "Cédula Trabajo Social (opcional)")]
    [StringLength(50)]
    public string? CedulaTrabajoSocial { get; set; }

    [Required]
    [Display(Name = "Tipo de receta")]
    public string TipoReceta { get; set; } = "ORDINARIA";

    [Range(2, 6, ErrorMessage = "Las entregas autorizadas para resurtible son de 2 a 6.")]
    [Display(Name = "Entregas autorizadas (si es resurtible)")]
    public int? EntregasAutorizadas { get; set; }

    [Display(Name = "Alergias validadas en expediente")]
    public bool AlergiasValidadas { get; set; } = true;

    public List<PartidaRecetaManual> Partidas { get; set; } =
        Enumerable.Range(0, VentanillaModel.Renglones).Select(_ => new PartidaRecetaManual()).ToList();
}

public sealed class PartidaRecetaManual
{
    public string? ClaveMedicamento { get; set; }

    [StringLength(100)]
    public string? Dosis { get; set; } = "1 dosis";

    [StringLength(80)]
    public string? ViaAdministracion { get; set; } = "ORAL";

    public int? FrecuenciaHoras { get; set; }

    public int? DuracionDias { get; set; }

    [Range(1, 5000, ErrorMessage = "Cantidad mínima 1.")]
    public int? CantidadSolicitada { get; set; } = 1;
}
