using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Pages.Dispensacion;

/// <summary>CDU-01: validación de vigencia de derechos IMSS / estudio socioeconómico de Trabajo Social.</summary>
[Authorize(Roles = RolesWeb.DispensacionVentanilla)]
public sealed class DerechosModel(FarmaciaApiClient api) : PaginaFarmacia
{
    [BindProperty]
    public FormularioDerechos Formulario { get; set; } = new();

    public DerechoPacienteResultado? Resultado { get; private set; }

    public void OnGet(string? pacienteUuid)
    {
        if (!string.IsNullOrWhiteSpace(pacienteUuid))
        {
            Formulario.PacienteUuid = pacienteUuid.Trim();
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        if (!FormularioValido())
        {
            return Page();
        }

        var respuesta = await api.PostAsync<DerechoPacienteResultado>("api/derechos/validar", "derechoPaciente", new
        {
            pacienteUuid = Formulario.PacienteUuid.Trim(),
            numeroCedulaTrabajoSocial = string.IsNullOrWhiteSpace(Formulario.NumeroCedulaTrabajoSocial)
                ? null
                : Formulario.NumeroCedulaTrabajoSocial.Trim(),
            nssCurp = string.IsNullOrWhiteSpace(Formulario.NssCurp)
                ? null
                : Formulario.NssCurp.Trim()
        }, cancelacion);

        if (Correcto(respuesta))
        {
            Resultado = respuesta.Datos;
        }

        return Page();
    }
}

public sealed class FormularioDerechos
{
    [Required(ErrorMessage = "Escribe el identificador (UUID) del paciente.")]
    [Display(Name = "Paciente (UUID)")]
    [StringLength(100)]
    public string PacienteUuid { get; set; } = string.Empty;

    [Display(Name = "Cédula de Trabajo Social (opcional)")]
    [StringLength(50)]
    public string? NumeroCedulaTrabajoSocial { get; set; }

    [Display(Name = "NSS o CURP (opcional)")]
    [StringLength(30)]
    public string? NssCurp { get; set; }
}
