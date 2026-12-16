using System.Diagnostics;
using System.Net;
using Farmacia.Web.Configuracion;
using Farmacia.Web.Modelos;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Farmacia.Web.Servicios;

/// <summary>
/// Arma el panel de disponibilidad. La web revisa por sí misma las dos APIs de Farmacia; la API interna le dice cómo
/// están las bases de datos y los módulos del hospital. Se guarda 15 s para no consultar en cada página.
/// </summary>
public sealed class EstadoServiciosService(
    FarmaciaApiClient api,
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache,
    IOptions<OpcionesApi> opciones,
    TimeProvider reloj,
    ILogger<EstadoServiciosService> logger)
{
    public const string ClienteSaludExterna = "salud-api-externa";
    private const string LlaveCache = "estado-servicios";
    private static readonly TimeSpan Vigencia = TimeSpan.FromSeconds(15);

    public async Task<PanelServicios> ObtenerAsync(bool actualizar = false, CancellationToken cancelacion = default)
    {
        if (!actualizar && cache.TryGetValue(LlaveCache, out PanelServicios? guardado) && guardado is not null)
        {
            return guardado;
        }

        var panel = await ConsultarAsync(actualizar, cancelacion);
        cache.Set(LlaveCache, panel, Vigencia);
        return panel;
    }

    private async Task<PanelServicios> ConsultarAsync(bool actualizar, CancellationToken cancelacion)
    {
        var servicios = new List<ServicioEstado>();
        var unaSolaApi = string.IsNullOrWhiteSpace(opciones.Value.UrlSaludExterna);
        var nombreInterna = unaSolaApi ? "API de Farmacia" : "API interna (para esta web)";

        var cronometro = Stopwatch.StartNew();
        var resultado = await api.GetAsync<List<ServicioEstado>>(
            actualizar ? "api/estado-servicios?actualizar=true" : "api/estado-servicios", cancelacion);
        var ahora = reloj.GetUtcNow();

        if (resultado.Codigo == HttpStatusCode.ServiceUnavailable && !resultado.Exito)
        {
            servicios.Add(new ServicioEstado("api-interna", nombreInterna, "PROPIO", EstadosServicio.SinRespuesta, null, ahora,
                "No contesta: las pantallas no pueden consultar ni registrar nada."));
        }
        else
        {
            servicios.Add(new ServicioEstado("api-interna", nombreInterna, "PROPIO", EstadosServicio.Disponible,
                cronometro.ElapsedMilliseconds, ahora, unaSolaApi
                    ? "Atiende a esta web y a los otros módulos."
                    : "Atiende solo a esta web, dentro de la red interna."));
        }

        if (!unaSolaApi)
        {
            servicios.Add(await RevisarApiExternaAsync(cancelacion));
        }

        if (resultado.Exito && resultado.Datos is { Count: > 0 } reportados)
        {
            servicios.AddRange(reportados);
        }
        else
        {
            // Sin la API interna no hay quién revise las bases ni los módulos.
            servicios.Add(SinDatos("bd-transaccional", "Base de datos transaccional", "PROPIO", ahora));
            servicios.Add(SinDatos("bd-replica", "Base de datos réplica (solo lectura)", "PROPIO", ahora));
            servicios.Add(SinDatos(ModulosExternos.Seguridad, "Seguridad Informática", "EXTERNO", ahora));
            servicios.Add(SinDatos(ModulosExternos.Almacen, "Almacén", "EXTERNO", ahora));
            servicios.Add(SinDatos(ModulosExternos.Expediente, "Expediente Clínico", "EXTERNO", ahora));
            servicios.Add(SinDatos(ModulosExternos.TrabajoSocial, "Trabajo Social", "EXTERNO", ahora));
        }

        return new PanelServicios(servicios, ahora);
    }

    private async Task<ServicioEstado> RevisarApiExternaAsync(CancellationToken cancelacion)
    {
        const string clave = "api-externa";
        const string nombre = "API externa (para los otros módulos)";
        var cronometro = Stopwatch.StartNew();
        try
        {
            var http = httpClientFactory.CreateClient(ClienteSaludExterna);
            using var respuesta = await http.GetAsync(opciones.Value.UrlSaludExterna, cancelacion);
            return respuesta.IsSuccessStatusCode
                ? new ServicioEstado(clave, nombre, "PROPIO", EstadosServicio.Disponible, cronometro.ElapsedMilliseconds, reloj.GetUtcNow(),
                    "Publica en el puerto 5109 solo las rutas del contrato.")
                : new ServicioEstado(clave, nombre, "PROPIO", EstadosServicio.SinRespuesta, null, reloj.GetUtcNow(),
                    $"Contestó HTTP {(int)respuesta.StatusCode}: no puede atender a los otros módulos.");
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancelacion.IsCancellationRequested))
        {
            logger.LogWarning("La API externa no respondió a la revisión de disponibilidad: {Error}", ex.Message);
            return new ServicioEstado(clave, nombre, "PROPIO", EstadosServicio.SinRespuesta, null, reloj.GetUtcNow(),
                "No contesta: los otros módulos no pueden llamar a Farmacia.");
        }
    }

    private static ServicioEstado SinDatos(string clave, string nombre, string tipo, DateTimeOffset ahora) =>
        new(clave, nombre, tipo, EstadosServicio.SinDatos, null, ahora, "Sin datos: la API interna no contesta.");
}
