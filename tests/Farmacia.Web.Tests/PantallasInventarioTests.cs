using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Farmacia.Web.Tests.Infraestructura;

namespace Farmacia.Web.Tests;

/// <summary>Catálogo, bloqueo de lotes, cadena de frío, condiciones ambientales y resguardos.</summary>
public sealed class PantallasInventarioTests
{
    private const string Lectura =
        """{"almacen":"Farmacia Central","origenSensor":"REF-01","temperatura":9,"humedad":null,"estado":"EXCURSION_TERMICA","alerta":true,"rangoMinimo":2,"rangoMaximo":8,"fechaHora":"2026-12-10T08:00:00","observaciones":null,"lotesEnRiesgo":[]}""";

    [Fact]
    public async Task Catalogo_MandaLosFiltrosYMuestraExistenciaYAlternativas()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/medicamentos", "medicamentos",
            """[{"claveMedicamento":"010000104200","denominacionGenerica":"Metformina","concentracion":"850 mg","presentacion":"Tableta","viasAdministracion":["ORAL"],"esControlado":false,"fraccionControlado":null,"requiereRedFria":false,"altoRiesgo":false,"activo":true}]""");
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/existencias", "existencia",
            """{"claveMedicamento":"010000104200","disponible":true,"cantidadDisponible":120,"alternativas":[{"claveMedicamento":"010000104300","nombreGenerico":"Glibenclamida","cantidadDisponible":85}]}""");
        var cliente = await ClienteAsync(fabrica, "responsable");

        var html = await HtmlAsync(await cliente.GetAsync("/Inventario/Catalogo?busqueda=metf&soloRedFria=true&clave=010000104200"));

        Assert.Contains("Metformina", html);
        Assert.Contains("Glibenclamida", html);
        Assert.Contains(fabrica.Api.A(HttpMethod.Get, "/api/medicamentos"),
            p => p.Consulta.Contains("busqueda=metf") && p.Consulta.Contains("soloRedFria=true"));
        Assert.Contains("claveMedicamento=010000104200", Assert.Single(fabrica.Api.A(HttpMethod.Get, "/api/existencias")).Consulta);
    }

    [Fact]
    public async Task Catalogo_MuestraElErrorDeLaApi()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.Responder(HttpMethod.Get, "/api/existencias", HttpStatusCode.NotFound,
            """{"errors":[{"code":"MEDICAMENTO_NO_ENCONTRADO","title":"Not Found","detail":"No existe un medicamento activo con clave '010000999900'.","status":404}]}""");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var html = await HtmlAsync(await cliente.GetAsync("/Inventario/Catalogo?clave=010000999900"));

        Assert.Contains("No existe un medicamento activo", html);
    }

    [Fact]
    public async Task BloqueoLotes_MandaAccionMotivoYResponsableYMuestraElFolio()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/lotes/bloqueos", "bloqueoLote",
            """{"folioMovimiento":"FAR-BLQ-PRUEBA","claveMedicamento":"010000010400","numeroLote":"LOT-PAR-2026A","estadoAnterior":"ACTIVO","estado":"BLOQUEADO","piezasInmovilizadas":200,"piezasReservadasAfectadas":0,"ubicaciones":[]}""",
            HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "supervisor");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/BloqueoLotes", null, FormularioBloqueo()));

        Assert.Contains("FAR-BLQ-PRUEBA", html);
        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/lotes/bloqueos")));
        Assert.Equal("BLOQUEAR", atributos.GetProperty("accion").GetString());
        Assert.Equal("Alerta sanitaria de prueba", atributos.GetProperty("motivo").GetString());
        Assert.Equal("COFEPRIS-2026-01", atributos.GetProperty("folioAlertaSanitaria").GetString());
        Assert.False(string.IsNullOrWhiteSpace(atributos.GetProperty("personalUuid").GetString()));
    }

    [Fact]
    public async Task BloqueoLotes_SinMotivo_NoLlamaALaApi()
    {
        using var fabrica = new FabricaWeb();
        var cliente = await ClienteAsync(fabrica, "supervisor");
        var campos = FormularioBloqueo();
        campos.Remove("Formulario.Motivo");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/BloqueoLotes", null, campos));

        Assert.Contains("Escribe el motivo.", AlertaDeError(html));
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/lotes/bloqueos"));
    }

    [Fact]
    public async Task CadenaFrio_ElFiltroHastaIncluyeTodoElDia()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/cadena-frio/lecturas", "lecturasCadenaFrio", $"[{Lectura}]");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var html = await HtmlAsync(await cliente.GetAsync(
            "/Inventario/CadenaFrio?Filtro.Almacen=Farmacia%20Central&Filtro.Hasta=2026-12-10&Filtro.SoloAlertas=true"));

        Assert.Contains("REF-01", html);
        var consulta = Assert.Single(fabrica.Api.A(HttpMethod.Get, "/api/cadena-frio/lecturas")).Consulta;
        Assert.Contains("hasta=2026-12-10T23:59:59", consulta);
        Assert.Contains("soloAlertas=true", consulta);
        Assert.Contains("almacen=Farmacia Central", consulta);
    }

    [Fact]
    public async Task CadenaFrio_RegistraLaLecturaYRechazaTemperaturasImposibles()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/cadena-frio/lecturas", "lecturaCadenaFrio", Lectura, HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "auxiliar");
        Dictionary<string, string> Campos(string temperatura) => new()
        {
            ["Formulario.Almacen"] = "Farmacia Central",
            ["Formulario.OrigenSensor"] = "REF-01",
            ["Formulario.Temperatura"] = temperatura,
            ["Formulario.Observaciones"] = "Puerta abierta"
        };

        await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/CadenaFrio", null, Campos("9")));

        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/cadena-frio/lecturas")));
        Assert.Equal(9m, atributos.GetProperty("temperatura").GetDecimal());
        Assert.False(string.IsNullOrWhiteSpace(atributos.GetProperty("personalUuid").GetString()));

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/CadenaFrio", null, Campos("70")));

        Assert.Contains("La temperatura debe estar entre -40 y 60", AlertaDeError(html));
        Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/cadena-frio/lecturas"));
    }

    [Fact]
    public async Task CondicionesAmbientales_LaLecturaNoExigeLosCamposDeFotoproteccion()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/condiciones-ambientales/lecturas", "lecturaAmbiental",
            """{"almacen":"Farmacia Central","origenSensor":null,"temperatura":26,"humedad":70,"iluminacion":300,"estado":"FUERA_DE_RANGO","alertas":["Humedad alta"],"fechaHora":"2026-12-10T08:00:00","observaciones":null}""",
            HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "responsable");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/CondicionesAmbientales", "Lectura", new()
        {
            ["Lectura.Almacen"] = "Farmacia Central",
            ["Lectura.Temperatura"] = "26",
            ["Lectura.Humedad"] = "70",
            ["Lectura.Iluminacion"] = "300"
        }));

        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/condiciones-ambientales/lecturas")));
        Assert.Equal(300m, atributos.GetProperty("iluminacion").GetDecimal());
        Assert.DoesNotContain("Elige el medicamento.", AlertaDeError(html));
    }

    [Fact]
    public async Task CondicionesAmbientales_FotoproteccionMandaLoteYMuestraElFolio()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/condiciones-ambientales/fotoproteccion", "verificacionFotoproteccion",
            """{"folioVerificacion":"FAR-FOT-PRUEBA","claveMedicamento":"010000412200","numeroLote":"LOT-IOH-2026A","almacen":"Farmacia Central","ubicacionFisica":null,"resultado":"NO_CONFORME","iluminacionLux":800,"fechaVerificacion":"2026-12-10T08:00:00"}""",
            HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "supervisor");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/CondicionesAmbientales", "Fotoproteccion", new()
        {
            ["Fotoproteccion.ClaveMedicamento"] = "010000412200",
            ["Fotoproteccion.NumeroLote"] = "LOT-IOH-2026A",
            ["Fotoproteccion.Almacen"] = "Farmacia Central",
            ["Fotoproteccion.ProteccionLuminica"] = "false",
            ["Fotoproteccion.IluminacionLux"] = "800"
        }));

        Assert.Contains("FAR-FOT-PRUEBA", html);
        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/condiciones-ambientales/fotoproteccion")));
        Assert.False(atributos.GetProperty("proteccionLuminica").GetBoolean());
        Assert.Equal("LOT-IOH-2026A", atributos.GetProperty("numeroLote").GetString());
    }

    [Fact]
    public async Task Resguardos_ElSupervisorNoPuedeAsignarCustodia()
    {
        using var fabrica = new FabricaWeb();
        var cliente = await ClienteAsync(fabrica, "supervisor");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Controlados/Resguardos", "Custodia", new()
        {
            ["Custodia.Almacen"] = "Farmacia Central",
            ["Custodia.Cargo"] = "Jefe de farmacia"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/AccesoDenegado", respuesta.Headers.Location?.AbsolutePath);
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/custodias"));
    }

    [Fact]
    public async Task Resguardos_RegistraElResguardoYMuestraElMensaje()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/resguardos", "resguardo",
            """{"folioResguardo":"FAR-RSG-PRUEBA","claveMedicamento":"010000210200","numeroLote":"LOT-MOR-2026A","almacen":"Farmacia Central","ubicacionAnterior":null,"ubicacionFisica":"Bóveda 1","tipoResguardo":"BOVEDA","custodio":null,"fechaAsignacion":"2026-12-10T08:00:00"}""",
            HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "responsable");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Controlados/Resguardos", "Resguardo", new()
        {
            ["Resguardo.ClaveMedicamento"] = "010000210200",
            ["Resguardo.NumeroLote"] = "LOT-MOR-2026A",
            ["Resguardo.Almacen"] = "Farmacia Central",
            ["Resguardo.UbicacionFisica"] = "Bóveda 1",
            ["Resguardo.TipoResguardo"] = "BOVEDA"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var destino = respuesta.Headers.Location!.OriginalString;
        Assert.Contains("almacen=", destino);
        Assert.Contains("FAR-RSG-PRUEBA", WebUtility.HtmlDecode(await cliente.GetStringAsync(destino)));
        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/resguardos")));
        Assert.Equal("BOVEDA", atributos.GetProperty("tipoResguardo").GetString());
    }

    private static Dictionary<string, string> FormularioBloqueo() => new()
    {
        ["Formulario.ClaveMedicamento"] = "010000010400",
        ["Formulario.NumeroLote"] = "LOT-PAR-2026A",
        ["Formulario.Accion"] = "BLOQUEAR",
        ["Formulario.Motivo"] = "Alerta sanitaria de prueba",
        ["Formulario.FolioAlertaSanitaria"] = "COFEPRIS-2026-01"
    };

    private static async Task<HttpClient> ClienteAsync(FabricaWeb fabrica, string usuario)
    {
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, usuario);
        return cliente;
    }

    private static async Task<string> HtmlAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Texto de la alerta de errores de la página, o vacío si no hay. Los mensajes de validación también vienen en
    /// los atributos data-val de cada campo, así que buscarlos en todo el HTML no prueba que se hayan mostrado.
    /// </summary>
    private static string AlertaDeError(string html) =>
        Regex.Match(html, "<div class=\"alert alert-danger\" role=\"alert\">(.*?)</div>", RegexOptions.Singleline).Groups[1].Value;

    private static JsonElement Atributos(PeticionRecibida peticion)
    {
        using var json = JsonDocument.Parse(peticion.Cuerpo!);
        return json.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }
}
