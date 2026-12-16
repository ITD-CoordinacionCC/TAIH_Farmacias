using System.Net;
using System.Text.RegularExpressions;
using Farmacia.Web.Servicios;
using Farmacia.Web.Tests.Infraestructura;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Farmacia.Web.Tests;

/// <summary>Panel de disponibilidad, indicador de la barra superior y avisos dentro de las pantallas.</summary>
public sealed class EstadoServiciosTests
{
    private const string Ruta = "/api/estado-servicios";

    [Theory]
    [InlineData("auxiliar")]
    [InlineData("farmaceutico")]
    [InlineData("responsable")]
    [InlineData("supervisor")]
    public async Task CualquierPerfil_VeElPanelYLoTieneEnElMenu(string usuario)
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica, almacen: "SIMULADO");
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, usuario);

        var respuesta = await cliente.GetAsync("/Sistema/EstadoServicios");
        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("Estado de servicios", html);
        Assert.Contains("Base de datos transaccional", html);
        Assert.Contains("Base de datos réplica (solo lectura)", html);
        Assert.Contains("Trabajo Social", html);
        Assert.Contains("href=\"/Sistema/EstadoServicios\"", html);
    }

    [Fact]
    public async Task Indicador_EsAmbarYNombraLoQueNoResponde()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica, almacen: "SIN_RESPUESTA");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/"));

        Assert.Contains("data-estado=\"SIN_RESPUESTA\"", html);
        Assert.Contains("1 servicio sin respuesta", html);
        Assert.Contains("Sin respuesta: Almacén", html);
    }

    [Fact]
    public async Task Indicador_AvisaCuandoHayModulosSimulados()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica, almacen: "SIMULADO", expediente: "SIMULADO");
        var cliente = await ClienteAsync(fabrica, "supervisor");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/"));

        Assert.Contains("data-estado=\"SIMULADO\"", html);
        Assert.Contains("Servicios en línea · 2 simulados", html);
    }

    [Fact]
    public async Task Indicador_EsVerdeCuandoTodoContesta()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica);
        var cliente = await ClienteAsync(fabrica, "farmaceutico");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/"));

        Assert.Contains("data-estado=\"DISPONIBLE\"", html);
        Assert.Contains(">Servicios en línea<", html);
    }

    [Fact]
    public async Task Aviso_SaleSoloEnLasPantallasQueDependenDelModulo()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica, almacen: "SIN_RESPUESTA");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var recepcion = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Abasto/RecepcionLotes"));
        var cadenaFrio = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Inventario/CadenaFrio"));
        var derechos = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Dispensacion/Derechos"));

        Assert.Contains("Almacén no responde:", recepcion);
        Assert.Contains("la recepción de lotes solo se verifica físicamente", recepcion);
        Assert.DoesNotContain("no responde:", cadenaFrio);
        // Derechos depende de Trabajo Social, que sí contesta.
        Assert.DoesNotContain("no responde:", derechos);
    }

    [Fact]
    public async Task Aviso_NoSaleSiElModuloEstaSimulado()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica, almacen: "SIMULADO");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Abasto/RecepcionLotes"));

        Assert.DoesNotContain("no responde:", html);
    }

    [Fact]
    public async Task Aviso_IncluyeASeguridadCuandoLaPantallaUsaUnModuloReal()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica, seguridad: "SIN_RESPUESTA");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Abasto/RecepcionLotes"));

        Assert.Contains("Seguridad Informática no responde:", html);
        Assert.DoesNotContain("Almacén no responde:", html);
    }

    [Fact]
    public async Task SiLaApiInternaNoContesta_ElPanelLoDiceYNoInventaDatos()
    {
        using var fabrica = new FabricaWeb();
        var cliente = await ClienteAsync(fabrica, "supervisor");
        fabrica.Api.Fallar(HttpMethod.Get, Ruta);

        var respuesta = await cliente.GetAsync("/Sistema/EstadoServicios?actualizar=true");
        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("API de Farmacia", html);
        Assert.Contains("Sin respuesta", html);
        Assert.Contains("Sin datos: la API interna no contesta.", html);
    }

    [Fact]
    public async Task ConDosApis_ElPanelRevisaTambienLaExterna()
    {
        using var fabrica = new FabricaWeb();
        using var conExterna = fabrica.WithWebHostBuilder(b => b.UseSetting("Api:UrlSaludExterna", "http://api-intermodular:5109/salud"));
        Reportar(fabrica);
        fabrica.Api.Fallar(HttpMethod.Get, "/salud");
        var cliente = conExterna.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Sistema/EstadoServicios"));

        Assert.Contains("API interna (para esta web)", html);
        Assert.Contains("API externa (para los otros módulos)", html);
        Assert.Contains("No contesta: los otros módulos no pueden llamar a Farmacia.", html);
    }

    [Theory]
    [InlineData("auxiliar")]
    [InlineData("responsable")]
    public async Task ElPanelIncluyeElReporteDeDependencias(string usuario)
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica);
        var cliente = await ClienteAsync(fabrica, usuario);

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Sistema/EstadoServicios"));

        Assert.Contains("href=\"#dependencias\"", html);
        Assert.Contains("id=\"dependencias\"", html);
        Assert.Contains(">Reporte de dependencias con otros módulos</h2>", html);
        Assert.Contains(">Resumen: lo que no se cumplió</h3>", html);
        Assert.Contains("Cuenta de servicio de Farmacia en Almacén", html);
        // Las tablas del Markdown salen como tablas, no como texto con barras.
        Assert.Contains("<div class=\"table-responsive\"><table class=\"table\">", html);
        Assert.DoesNotContain("|-----", html);
    }

    [Fact]
    public async Task CadaModuloDelHospitalEnlazaASuSeccionDelReporte()
    {
        using var fabrica = new FabricaWeb();
        Reportar(fabrica);
        var cliente = await ClienteAsync(fabrica, "supervisor");

        var html = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Sistema/EstadoServicios"));

        Assert.Equal(4, ReporteDependencias.AnclaPorModulo.Count);
        foreach (var ancla in ReporteDependencias.AnclaPorModulo.Values)
        {
            Assert.Contains($"href=\"#{ancla}\"", html);
            Assert.Contains($"id=\"{ancla}\"", html);
        }
    }

    [Fact]
    public void LosEnlacesInternosDelReporteLlevanASuSeccion()
    {
        var html = ReporteDependencias.ComoHtml();

        // Markdig codifica el enlace (#c%C3%B3mo-…) y el navegador lo decodifica antes de buscar el id.
        var enlaces = Regex.Matches(html, "href=\"#([^\"]+)\"").Select(m => Uri.UnescapeDataString(m.Groups[1].Value)).ToList();
        Assert.NotEmpty(enlaces);
        foreach (var ancla in enlaces)
        {
            Assert.Contains($"id=\"{ancla}\"", html);
        }
    }

    private static async Task<HttpClient> ClienteAsync(FabricaWeb fabrica, string usuario)
    {
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, usuario);
        return cliente;
    }

    /// <summary>Configura lo que la API interna reporta de las bases y los módulos.</summary>
    private static void Reportar(FabricaWeb fabrica, string seguridad = "DISPONIBLE", string almacen = "DISPONIBLE",
        string expediente = "DISPONIBLE", string trabajoSocial = "DISPONIBLE")
    {
        static string Servicio(string clave, string nombre, string tipo, string estado) =>
            $$"""{"clave":"{{clave}}","nombre":"{{nombre}}","tipo":"{{tipo}}","estado":"{{estado}}","latenciaMs":4,"revisadoEn":"2026-12-16T15:00:00Z","detalle":"Detalle de {{nombre}}."}""";

        var servicios = string.Join(",",
            Servicio("bd-transaccional", "Base de datos transaccional", "PROPIO", "DISPONIBLE"),
            Servicio("bd-replica", "Base de datos réplica (solo lectura)", "PROPIO", "DISPONIBLE"),
            Servicio("seguridad", "Seguridad Informática", "EXTERNO", seguridad),
            Servicio("almacen", "Almacén", "EXTERNO", almacen),
            Servicio("expediente", "Expediente Clínico", "EXTERNO", expediente),
            Servicio("trabajo-social", "Trabajo Social", "EXTERNO", trabajoSocial));
        fabrica.Api.ResponderDatos(HttpMethod.Get, Ruta, "estadoServicios", $"[{servicios}]");
    }
}
