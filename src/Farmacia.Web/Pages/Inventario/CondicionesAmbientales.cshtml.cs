using System.ComponentModel.DataAnnotations;
using Farmacia.Web.Modelos;
using Farmacia.Web.Paginas;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Farmacia.Web.Pages.Inventario;

/// <summary>CDU-18: temperatura, humedad e iluminación de los almacenes y verificación de fotoprotección de lotes.</summary>
[Authorize(Roles = RolesWeb.CondicionesAmbientales)]
public sealed class CondicionesAmbientalesModel(FarmaciaApiClient api, CatalogoService catalogo) : PaginaFarmacia
{
    [BindProperty(SupportsGet = true)]
    public FiltroLecturas Filtro { get; set; } = new();

    [BindProperty]
    public FormularioLecturaAmbiental Lectura { get; set; } = new();

    [BindProperty]
    public FormularioFotoproteccion Fotoproteccion { get; set; } = new();

    public LecturaAmbiental? LecturaRegistrada { get; private set; }

    public VerificacionFotoproteccion? Verificacion { get; private set; }

    public IReadOnlyList<LecturaAmbiental> Lecturas { get; private set; } = [];

    public List<SelectListItem> Almacenes { get; private set; } = [];

    public List<SelectListItem> Medicamentos { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancelacion) => await CargarAsync(cancelacion);

    public async Task<IActionResult> OnPostLecturaAsync(CancellationToken cancelacion)
    {
        if (FormularioValido(nameof(Lectura)))
        {
            var l = Lectura;
            var resultado = await api.PostAsync<LecturaAmbiental>("api/condiciones-ambientales/lecturas", "lecturaAmbiental", new
            {
                almacen = l.Almacen,
                origenSensor = l.OrigenSensor,
                temperatura = l.Temperatura,
                humedad = l.Humedad,
                iluminacion = l.Iluminacion,
                personalUuid = PersonalUuid,
                observaciones = l.Observaciones
            }, cancelacion);

            if (Correcto(resultado))
            {
                LecturaRegistrada = resultado.Datos;
                Lectura = new FormularioLecturaAmbiental { Almacen = l.Almacen };
                ModelState.Clear();
            }
        }

        await CargarAsync(cancelacion);
        return Page();
    }

    public async Task<IActionResult> OnPostFotoproteccionAsync(CancellationToken cancelacion)
    {
        if (FormularioValido(nameof(Fotoproteccion)))
        {
            var f = Fotoproteccion;
            var resultado = await api.PostAsync<VerificacionFotoproteccion>("api/condiciones-ambientales/fotoproteccion", "verificacionFotoproteccion", new
            {
                claveMedicamento = f.ClaveMedicamento,
                numeroLote = f.NumeroLote,
                almacen = f.Almacen,
                ubicacionFisica = f.UbicacionFisica,
                proteccionLuminica = f.ProteccionLuminica,
                iluminacionLux = f.IluminacionLux,
                personalUuid = PersonalUuid,
                observaciones = f.Observaciones
            }, cancelacion);

            if (Correcto(resultado))
            {
                Verificacion = resultado.Datos;
            }
        }

        await CargarAsync(cancelacion);
        return Page();
    }

    private async Task CargarAsync(CancellationToken cancelacion)
    {
        Almacenes = catalogo.OpcionesAlmacenes();
        Medicamentos = await catalogo.OpcionesMedicamentosAsync(cancelacion: cancelacion);
        var resultado = await api.GetAsync<List<LecturaAmbiental>>(Filtro.Ruta("api/condiciones-ambientales/lecturas"), cancelacion);
        if (Correcto(resultado))
        {
            Lecturas = resultado.Datos ?? [];
        }
    }
}

public sealed class FormularioLecturaAmbiental
{
    [Required(ErrorMessage = "Elige el almacén.")]
    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [StringLength(60)]
    [Display(Name = "Sensor")]
    public string? OrigenSensor { get; set; }

    [Required(ErrorMessage = "Escribe la temperatura.")]
    [Range(-40, 60, ErrorMessage = "La temperatura debe estar entre -40 y 60 °C.")]
    [Display(Name = "Temperatura (°C)")]
    public decimal? Temperatura { get; set; }

    [Required(ErrorMessage = "Escribe la humedad.")]
    [Range(0, 100, ErrorMessage = "La humedad va de 0 a 100 %.")]
    [Display(Name = "Humedad (%)")]
    public decimal? Humedad { get; set; }

    [Range(0, 100000)]
    [Display(Name = "Iluminación (lux)")]
    public decimal? Iluminacion { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}

public sealed class FormularioFotoproteccion
{
    [Required(ErrorMessage = "Elige el medicamento.")]
    [Display(Name = "Medicamento")]
    public string? ClaveMedicamento { get; set; }

    [Required(ErrorMessage = "Escribe el número de lote.")]
    [StringLength(80)]
    [Display(Name = "Lote")]
    public string? NumeroLote { get; set; }

    [Required(ErrorMessage = "Elige el almacén.")]
    [Display(Name = "Almacén")]
    public string? Almacen { get; set; }

    [StringLength(100)]
    [Display(Name = "Ubicación física")]
    public string? UbicacionFisica { get; set; }

    [Display(Name = "El lote está protegido de la luz")]
    public bool ProteccionLuminica { get; set; } = true;

    [Range(0, 100000)]
    [Display(Name = "Iluminación medida (lux)")]
    public decimal? IluminacionLux { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }
}
