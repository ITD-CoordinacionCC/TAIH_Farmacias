using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Farmacia.Web.Navegacion;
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
                // {yo} es el personalUuid de quien inició sesión; estas pruebas entran como auxiliar.
                valor = valor.Replace("{yo}", PersonalAuxiliar, StringComparison.Ordinal);
                return Marcador().Replace(valor, "120000");
            });
    }

    /// <summary>
    /// Cada perfil tiene ejemplos en cada pantalla que puede abrir, todas las pantallas del menú tienen ejemplos, y
    /// a ningún perfil se le ofrece un ejemplo de una pantalla que no puede abrir.
    /// </summary>
    [Fact]
    public async Task CadaPerfilTieneEjemplosEnCadaPantallaQuePuedeAbrir()
    {
        using var fabrica = new FabricaWeb();
        var clientes = await ClientesPorPerfilAsync(fabrica);
        var ejemplos = EjemplosPorPantalla(await clientes["auxiliar"].GetStringAsync("/js/ejemplos-demo.js"));

        var sinEjemplos = Menu.Opciones.Select(o => o.Pagina.ToLowerInvariant()).Where(p => !ejemplos.ContainsKey(p)).ToList();
        Assert.True(sinEjemplos.Count == 0, $"Pantallas del menú sin ejemplos: {string.Join(", ", sinEjemplos)}.");

        var problemas = new List<string>();
        foreach (var (ruta, lista) in ejemplos)
        {
            foreach (var (perfil, cliente) in clientes)
            {
                var abre = (await cliente.GetAsync(ruta)).StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect;
                var tiene = lista.Any(e => e.Roles.Contains(perfil));
                if (abre && !tiene)
                {
                    problemas.Add($"{perfil} abre {ruta} y no tiene ejemplos");
                }
                else if (!abre && tiene)
                {
                    problemas.Add($"{perfil} no puede abrir {ruta} y se le ofrece un ejemplo");
                }
            }
        }

        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    /// <summary>
    /// El botón que pide pulsar cada ejemplo existe para cada perfil al que se le ofrece. Así un ejemplo de una acción
    /// restringida (registrar en el libro, configurar reglas…) no se ofrece a un perfil que solo consulta.
    /// Se revisan los ejemplos cuya pantalla no depende de un folio que todavía no existe.
    /// </summary>
    [Fact]
    public async Task ElBotonDeCadaEjemploExisteParaCadaPerfilAlQueSeOfrece()
    {
        using var fabrica = new FabricaWeb();
        var clientes = await ClientesPorPerfilAsync(fabrica);
        var ejemplos = EjemplosPorPantalla(await clientes["auxiliar"].GetStringAsync("/js/ejemplos-demo.js"));

        var problemas = new List<string>();
        var revisados = 0;
        foreach (var (ruta, lista) in ejemplos)
        {
            foreach (var ejemplo in lista.Where(e => e.Boton is not null && e.Url?.Contains('{') != true))
            {
                var destino = ejemplo.Url switch
                {
                    null => ruta,
                    var url when url.StartsWith('?') => ruta + url,
                    var url => url
                };
                foreach (var perfil in ejemplo.Roles)
                {
                    var html = WebUtility.HtmlDecode(await clientes[perfil].GetStringAsync(destino));
                    revisados++;
                    if (!Regex.IsMatch(html, $@">\s*{Regex.Escape(ejemplo.Boton!)}\s*<"))
                    {
                        problemas.Add($"«{ejemplo.Titulo}»: {perfil} no tiene el botón «{ejemplo.Boton}» en {destino}");
                    }
                }
            }
        }

        Assert.True(revisados > 40, $"Solo se revisaron {revisados} combinaciones de ejemplo y perfil.");
        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    private static readonly string[] Perfiles = ["auxiliar", "farmaceutico", "responsable", "supervisor"];

    /// <summary>personalUuid del usuario de prueba "auxiliar" (appsettings.Development.json de la Web).</summary>
    private const string PersonalAuxiliar = "668d98d4-6014-49e2-b057-06a24b89c005";

    private sealed record Ejemplo(string Titulo, string[] Roles, string? Url, string? Boton);

    private static async Task<Dictionary<string, HttpClient>> ClientesPorPerfilAsync(FabricaWeb fabrica)
    {
        var clientes = new Dictionary<string, HttpClient>();
        foreach (var perfil in Perfiles)
        {
            var cliente = fabrica.NuevoCliente();
            await FabricaWeb.IniciarSesionAsync(cliente, perfil);
            clientes[perfil] = cliente;
        }
        return clientes;
    }

    /// <summary>Lee del script cada pantalla con sus ejemplos: título, perfiles, URL y botón.</summary>
    private static Dictionary<string, List<Ejemplo>> EjemplosPorPantalla(string script)
    {
        var constantes = ConstanteDelScript().Matches(script).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var fin = script.IndexOf("\n    };", script.IndexOf("const EJEMPLOS", StringComparison.Ordinal), StringComparison.Ordinal);
        var rutas = RutaDeEjemplos().Matches(script[..fin]).ToList();
        var resultado = new Dictionary<string, List<Ejemplo>>();
        for (var i = 0; i < rutas.Count; i++)
        {
            var desde = rutas[i].Index;
            var hasta = i + 1 < rutas.Count ? rutas[i + 1].Index : fin;
            var bloques = script[desde..hasta].Split("titulo: '")[1..];
            resultado[rutas[i].Groups[1].Value] = bloques.Select(b => new Ejemplo(
                b[..b.IndexOf('\'')],
                RolesDelEjemplo().Match(b).Groups[1].Value
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(r => r.StartsWith('\'') ? r.Trim('\'') : constantes.GetValueOrDefault(r, r))
                    .ToArray(),
                UrlDelEjemplo().Match(b) is { Success: true } url ? url.Groups[1].Value : null,
                BotonDelEjemplo().Match(b) is { Success: true } boton ? boton.Groups[1].Value : null)).ToList();
        }
        return resultado;
    }

    [GeneratedRegex(@"roles: \[([^\]]*)\]")]
    private static partial Regex RolesDelEjemplo();

    [GeneratedRegex(@"\burl: '([^']*)'")]
    private static partial Regex UrlDelEjemplo();

    [GeneratedRegex(@"\bboton: '([^']*)'")]
    private static partial Regex BotonDelEjemplo();

    [GeneratedRegex(@"^\s{8}'(/[a-z]+/[a-z]+)': \[", RegexOptions.Multiline)]
    private static partial Regex RutaDeEjemplos();

    [GeneratedRegex(@"const ([A-Z_]+) = '([^']*)';")]
    private static partial Regex ConstanteDelScript();

    [GeneratedRegex(@"'([A-Za-z][\w.\[\]]*)':\s*('[^']*'|true|false|-?\d+(?:\.\d+)?|[A-Z][A-Z_]+)")]
    private static partial Regex CampoDelEjemplo();

    [GeneratedRegex(@"\{[^{}]+\}")]
    private static partial Regex Marcador();
}
