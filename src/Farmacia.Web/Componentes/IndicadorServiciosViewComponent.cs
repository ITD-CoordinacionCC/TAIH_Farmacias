using Farmacia.Web.Modelos;
using Farmacia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;

namespace Farmacia.Web.Componentes;

/// <summary>
/// Indicador de la barra superior: verde si todo contesta, ámbar si algo no responde, azul si hay módulos simulados.
/// Nunca rompe la página: si no puede consultar, no muestra nada.
/// </summary>
public sealed class IndicadorServiciosViewComponent(EstadoServiciosService estado, ILogger<IndicadorServiciosViewComponent> logger)
    : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        try
        {
            return View(await estado.ObtenerAsync(cancelacion: HttpContext.RequestAborted));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "No se pudo armar el indicador de servicios");
            return Content(string.Empty);
        }
    }
}

/// <summary>
/// Aviso dentro de una pantalla cuando no responde un módulo del que depende. Seguridad cuenta para cualquier
/// pantalla con un módulo real, porque sin su token Farmacia no puede llamar a los demás.
/// </summary>
public sealed class AvisoDependenciasViewComponent(EstadoServiciosService estado, ILogger<AvisoDependenciasViewComponent> logger)
    : ViewComponent
{
    public static readonly IReadOnlyDictionary<string, string> Consecuencias = new Dictionary<string, string>
    {
        [ModulosExternos.TrabajoSocial] =
            "no se puede confirmar la vigencia de derechos ni la cédula del médico, así que las recetas no se procesan hasta que vuelva.",
        [ModulosExternos.Almacen] =
            "los requerimientos quedan pendientes y se reintentan, el seguimiento no se actualiza y la recepción de lotes solo se verifica físicamente.",
        [ModulosExternos.Expediente] =
            "no llegan la edad, el peso ni los laboratorios del paciente: hay que capturarlos a mano, y los medios de contraste quedan pendientes de validación renal.",
        [ModulosExternos.Seguridad] =
            "Farmacia no puede obtener su token de servicio, así que las consultas a los otros módulos pueden fallar."
    };

    public async Task<IViewComponentResult> InvokeAsync(string[] modulos)
    {
        try
        {
            var panel = await estado.ObtenerAsync(cancelacion: HttpContext.RequestAborted);
            var afectados = panel.Servicios
                .Where(s => modulos.Contains(s.Clave) && s.Estado == EstadosServicio.SinRespuesta)
                .ToList();

            var algunoReal = panel.Servicios.Any(s => modulos.Contains(s.Clave) && s.Estado != EstadosServicio.Simulado);
            if (algunoReal && panel.Buscar(ModulosExternos.Seguridad) is { Estado: EstadosServicio.SinRespuesta } seguridad
                && !afectados.Contains(seguridad))
            {
                afectados.Insert(0, seguridad);
            }

            return afectados.Count == 0 ? Content(string.Empty) : View(afectados);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "No se pudo revisar las dependencias de la pantalla");
            return Content(string.Empty);
        }
    }
}
