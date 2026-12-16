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
        var clientes = new List<HttpClient>();
        foreach (var usuario in new[] { "auxiliar", "farmaceutico", "responsable", "supervisor" })
        {
            var cliente = fabrica.NuevoCliente();
            await FabricaWeb.IniciarSesionAsync(cliente, usuario);
            clientes.Add(cliente);
        }

        var script = await clientes[0].GetStringAsync("/js/ejemplos-demo.js");
        var rutas = RutaDeEjemplos().Matches(script).Select(m => m.Groups[1].Value).ToList();

        Assert.True(rutas.Count >= 29, $"Se esperaban las 29 pantallas con ejemplos y hay {rutas.Count}.");
        foreach (var ruta in rutas)
        {
            // Una pantalla de otro rol responde 404 como si no existiera: basta con que algún rol la abra
            // (200, o 302 si sin folio regresa a su lista).
            var estados = new List<HttpStatusCode>();
            foreach (var cliente in clientes)
            {
                estados.Add((await cliente.GetAsync(ruta)).StatusCode);
            }

            Assert.True(estados.Any(e => e is HttpStatusCode.OK or HttpStatusCode.Redirect),
                $"Ningún rol pudo abrir {ruta}: {string.Join(", ", estados.Select(e => (int)e))}.");
        }
    }

    /// <summary>
    /// Los ejemplos que registran algo deben pasar la validación de la propia Web: si les falta un campo obligatorio,
    /// la pantalla los rechaza y nunca llegan a la API.
    /// </summary>
    [Theory]
    [InlineData("/Dispensacion/Ventanilla", "Registrar", "CDU-02 · Receta ordinaria (paracetamol)", "/api/recetas", "medicoPersonalUuid")]
    [InlineData("/Dispensacion/Ventanilla", "Registrar", "CDU-03 · Receta resurtible de metformina (3 entregas)", "/api/recetas", "medicoPersonalUuid")]
    [InlineData("/Dispensacion/Ventanilla", "Registrar", "CDU-05 · Receta de insulina glargina (genera vale)", "/api/recetas", "medicoPersonalUuid")]
    [InlineData("/Dispensacion/Ventanilla", "Entregar", "CDU-04 · Entregar la última receta", "/api/recetas/FAR-REC-1/entregar", "identidadConfirmada")]
    [InlineData("/Hospitalizacion/DespachosHospitalarios", "Solicitar", "CDU-08 · Kit quirúrgico con propofol y morfina", "/api/despachos-hospitalarios", "anestesiologoUuid")]
    [InlineData("/Hospitalizacion/DespachosHospitalarios", "Solicitar", "CDU-08 · Dosis unitaria a piso (cama 204-B)", "/api/despachos-hospitalarios", "ordenUuid")]
    [InlineData("/Hospitalizacion/DespachosHospitalarios", "ConciliarKit", "CDU-08 · Conciliar el último kit", "/api/despachos-hospitalarios/FAR-DSP-1/conciliar-consumo", "hojaConsumoReferencia")]
    public async Task ElEjemploPasaLaValidacionDeLaWebYLlegaALaApi(string pagina, string handler, string titulo, string rutaApi, string campoLleno)
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");
        var script = await cliente.GetStringAsync("/js/ejemplos-demo.js");

        var campos = CamposDelEjemplo(script, titulo);
        campos["folio"] = rutaApi.Contains("FAR-DSP-1") ? "FAR-DSP-1" : "FAR-REC-1";
        await FabricaWeb.EnviarFormularioAsync(cliente, pagina, handler, campos);

        var peticion = Assert.Single(fabrica.Api.A(HttpMethod.Post, rutaApi));
        Assert.Matches($"\"{campoLleno}\":(true|\"[^\"]+\")", peticion.Cuerpo!);
    }

    /// <summary>Lee los campos de un ejemplo: resuelve las constantes del script y cambia {marcadores} por un valor fijo.</summary>
    private static Dictionary<string, string> CamposDelEjemplo(string script, string titulo)
    {
        var constantes = ConstanteDelScript().Matches(script).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var inicio = script.IndexOf($"titulo: '{titulo}'", StringComparison.Ordinal);
        Assert.True(inicio >= 0, $"No está el ejemplo «{titulo}».");
        var fin = script.IndexOf("titulo: '", inicio + 1, StringComparison.Ordinal);
        var bloque = script[inicio..(fin < 0 ? script.Length : fin)];

        return CampoDelEjemplo().Matches(bloque).ToDictionary(
            m => m.Groups[1].Value,
            m =>
            {
                var valor = m.Groups[2].Value;
                valor = valor.StartsWith('\'') ? valor[1..^1] : constantes.GetValueOrDefault(valor, valor);
                return Marcador().Replace(valor, "120000");
            });
    }

    [GeneratedRegex(@"^\s{8}'(/[a-z]+/[a-z]+)': \[", RegexOptions.Multiline)]
    private static partial Regex RutaDeEjemplos();

    [GeneratedRegex(@"const ([A-Z_]+) = '([^']*)';")]
    private static partial Regex ConstanteDelScript();

    [GeneratedRegex(@"'([A-Za-z][\w.\[\]]*)':\s*('[^']*'|true|false|-?\d+(?:\.\d+)?|[A-Z][A-Z_]+)")]
    private static partial Regex CampoDelEjemplo();

    [GeneratedRegex(@"\{[^{}]+\}")]
    private static partial Regex Marcador();
}
