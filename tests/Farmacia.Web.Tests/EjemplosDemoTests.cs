using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Farmacia.Web.Tests.Infraestructura;
using Microsoft.AspNetCore.Hosting;

namespace Farmacia.Web.Tests;

/// <summary>Botón "Ejemplos" de la demostración (Demo:Ejemplos, encendido en Development).</summary>
public sealed partial class EjemplosDemoTests
{
    [Fact]
    public async Task ConLaDemoEncendida_LasPantallasTraenElBotonYElScriptDeEjemplos()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();

        var login = await cliente.GetStringAsync("/Login");
        Assert.DoesNotContain("ejemplos-demo", login);

        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");
        var pagina = await cliente.GetStringAsync("/Dispensacion/Ventanilla");

        Assert.Contains("id=\"ejemplos-demo\"", pagina);
        Assert.Contains("/js/ejemplos-demo.", pagina); // con huella de versión: ejemplos-demo.<hash>.js
    }

    [Fact]
    public async Task ConLaDemoApagada_NoHayBotonNiFolios()
    {
        using var fabricaBase = new FabricaWeb();
        using var fabrica = fabricaBase.WithWebHostBuilder(b => b.UseSetting("Demo:Ejemplos", "false"));
        var cliente = fabrica.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        Assert.DoesNotContain("ejemplos-demo", await cliente.GetStringAsync("/Dispensacion/Ventanilla"));
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync("/Demo/Folios")).StatusCode);
    }

    [Fact]
    public async Task Folios_RegresaLosUltimosFoliosDeLaApi()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/demo/ultimos-folios", "ultimosFolios",
            """{"folioReceta":"FAR-REC-261211-AAAA","foliosVales":"FAR-VAL-261211-BBBB"}""");
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        using var doc = JsonDocument.Parse(await cliente.GetStringAsync("/Demo/Folios"));

        Assert.Equal("FAR-REC-261211-AAAA", doc.RootElement.GetProperty("folioReceta").GetString());
        Assert.Equal("FAR-VAL-261211-BBBB", doc.RootElement.GetProperty("foliosVales").GetString());
    }

    [Fact]
    public async Task CadaPantallaDeLosEjemplosExiste()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "supervisor");

        var script = await cliente.GetStringAsync("/js/ejemplos-demo.js");
        var rutas = RutaDeEjemplos().Matches(script).Select(m => m.Groups[1].Value).ToList();

        Assert.True(rutas.Count >= 29, $"Se esperaban las 29 pantallas con ejemplos y hay {rutas.Count}.");
        foreach (var ruta in rutas)
        {
            var respuesta = await cliente.GetAsync(ruta);
            // 302 = la pantalla existe pero es de otro rol (AccesoDenegado); lo que no puede pasar es un 404.
            Assert.True(respuesta.StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect, $"{ruta} respondió {(int)respuesta.StatusCode}.");
        }
    }

    [GeneratedRegex(@"^\s{8}'(/[a-z]+/[a-z]+)': \[", RegexOptions.Multiline)]
    private static partial Regex RutaDeEjemplos();
}
