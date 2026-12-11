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

namespace Farmacia.Web.Pages.Hospitalizacion;

/// <summary>CDU-09: conciliación de devoluciones de medicación no administrada (reingreso íntegro o merma).</summary>
[Authorize(Roles = RolesWeb.Devoluciones)]
public sealed class DevolucionesModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    public const int Renglones = 3;

    [BindProperty]
    public FormularioDevolucion Formulario { get; set; } = new();

    public DevolucionResultado? Resultado { get; private set; }
    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public List<SelectListItem> Modulos { get; } =
    [
        new("Piso Hospitalario (HOS)", "HOS"),
        new("Quirófano (QX)", "QX"),
        new("Urgencias (URG)", "URG"),
        new("Farmacia (FAR)", "FAR")
    ];

    public List<SelectListItem> Condiciones { get; } =
        CatalogoService.Opciones([CondicionDevolucion.Integro, CondicionDevolucion.Danado, CondicionDevolucion.Caducado, CondicionDevolucion.NoApto]);

    public async Task OnGetAsync(CancellationToken cancelacion) =>
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        var partidas = Formulario.Partidas.Where(p => !string.IsNullOrWhiteSpace(p.ClaveMedicamento)).ToList();
        if (partidas.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Agrega al menos un medicamento devuelto.");
        }

        if (!FormularioValido(nameof(Formulario)))
        {
            Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
            return Page();
        }

        var f = Formulario;
        var folioRef = string.IsNullOrWhiteSpace(f.FolioReferencia)
            ? $"DEV-WEB-{DateTime.Now:HHmmss}-{RandomNumberGenerator.GetHexString(4)}"
            : f.FolioReferencia.Trim();

        var res = await api.PostAsync<DevolucionResultado>("api/devoluciones", "devolucionMedicacion", new
        {
            moduloOrigen = f.ModuloOrigen,
            folioReferencia = folioRef,
            folioDespachoOrigen = string.IsNullOrWhiteSpace(f.FolioDespachoOrigen) ? null : f.FolioDespachoOrigen.Trim(),
            pacienteUuid = string.IsNullOrWhiteSpace(f.PacienteUuid) ? null : f.PacienteUuid.Trim(),
            personalUuid = PersonalUuid,
            motivo = f.Motivo.Trim(),
            partidas = partidas.Select(p =>
            {
                var esIntegro = p.Condicion == CondicionDevolucion.Integro;
                return new
                {
                    claveMedicamento = p.ClaveMedicamento,
                    numeroLote = string.IsNullOrWhiteSpace(p.NumeroLote) ? null : p.NumeroLote.Trim(),
                    cantidadDevuelta = p.CantidadDevuelta!.Value,
                    empaqueIntegro = esIntegro,
                    condicion = p.Condicion
                };
            })
        }, cancelacion);

        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        if (Correcto(res))
        {
            Resultado = res.Datos;
            Exito = $"Devolución conciliada con folio {Resultado!.FolioDevolucion} ({Formato.Texto(Resultado.Estado)}).";
        }

        return Page();
    }
}

public sealed class FormularioDevolucion
{
    [Required]
    [Display(Name = "Área que devuelve")]
    public string ModuloOrigen { get; set; } = "HOS";

    [Display(Name = "Folio despacho origen (opcional)")]
    [StringLength(60)]
    public string? FolioDespachoOrigen { get; set; }

    [Display(Name = "Folio referencia (opcional)")]
    [StringLength(50)]
    public string? FolioReferencia { get; set; }

    [Display(Name = "Paciente (UUID, opcional)")]
    [StringLength(100)]
    public string? PacienteUuid { get; set; }

    [Required(ErrorMessage = "Escribe el motivo de la devolución.")]
    [Display(Name = "Motivo de devolución")]
    [StringLength(200)]
    public string Motivo { get; set; } = "Indicación médica suspendida / sobrante sin usar";

    public List<PartidaDevolucionWeb> Partidas { get; set; } =
        Enumerable.Range(0, DevolucionesModel.Renglones).Select(_ => new PartidaDevolucionWeb()).ToList();
}

public sealed class PartidaDevolucionWeb
{
    public string? ClaveMedicamento { get; set; }
    public string? NumeroLote { get; set; }

    [Range(1, 2000, ErrorMessage = "Cantidad mínima 1.")]
    public int? CantidadDevuelta { get; set; } = 1;

    public string Condicion { get; set; } = CondicionDevolucion.Integro;
}
