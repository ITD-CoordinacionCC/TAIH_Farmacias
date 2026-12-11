using System.Net;
using System.Text.Json;
using Farmacia.Web.Tests.Infraestructura;

namespace Farmacia.Web.Tests;

/// <summary>Prescripción, alternativas, requerimientos, recepción de lotes y despachos especializados.</summary>
public sealed class PantallasValidacionAbastoTests
{
    private const string RutaDetalle = "/api/requerimientos/FAR-REQ-1";

    [Fact]
    public async Task Prescripcion_SoloMandaLosRenglonesConMedicamentoYMuestraLasAlertas()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/validacion-clinica/prescripcion", "validacionPrescripcion",
            """{"folioReceta":null,"grupoEtario":"ADULTO","resultado":"CON_ALERTAS","dosisValidada":false,"viaValidada":true,"alertasLasaDetectadas":false,"alertas":[{"claveMedicamento":"010000010400","nombreMedicamento":"Paracetamol","tipo":"DOSIS_MAXIMA","severidad":"ALTA","mensaje":"La dosis diaria supera el máximo permitido.","medicamentoSimilar":null,"medidaPrevencion":null}]}""");
        var cliente = await ClienteAsync(fabrica, "farmaceutico");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/ValidacionClinica/Prescripcion", null, new()
        {
            ["Formulario.GrupoEtario"] = "ADULTO",
            ["Formulario.Partidas[0].ClaveMedicamento"] = "010000010400",
            ["Formulario.Partidas[0].Dosis"] = "1 g",
            ["Formulario.Partidas[0].ViaAdministracion"] = "ORAL",
            ["Formulario.Partidas[0].FrecuenciaHoras"] = "4"
        }));

        Assert.Contains("La dosis diaria supera el máximo permitido.", html);
        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/validacion-clinica/prescripcion")));
        Assert.Equal(1, atributos.GetProperty("partidas").GetArrayLength());
    }

    [Fact]
    public async Task Prescripcion_SinMedicamentos_NoLlamaALaApi()
    {
        using var fabrica = new FabricaWeb();
        var cliente = await ClienteAsync(fabrica, "supervisor");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/ValidacionClinica/Prescripcion", null, new()
        {
            ["Formulario.GrupoEtario"] = "ADULTO"
        }));

        Assert.Contains("Agrega al menos un medicamento.", html);
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/validacion-clinica/prescripcion"));
    }

    [Fact]
    public async Task Alternativas_ConClaveMuestraLasDisponibles()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/alternativas-terapeuticas", "alternativasTerapeuticas",
            """[{"claveMedicamento":"010000104300","nombre":"Glibenclamida","concentracion":"5 mg","cantidadDisponible":85,"justificacion":"Misma indicación","requiereAutorizacionMedica":true}]""");
        var cliente = await ClienteAsync(fabrica, "farmaceutico");

        var html = await HtmlAsync(await cliente.GetAsync("/ValidacionClinica/Alternativas?clave=010000104200"));

        Assert.Contains("Glibenclamida", html);
        Assert.Contains("claveOrigen=010000104200",
            Assert.Single(fabrica.Api.A(HttpMethod.Get, "/api/alternativas-terapeuticas")).Consulta);
    }

    [Fact]
    public async Task Alternativas_EditarUsaPutYAgregarUsaPost()
    {
        using var fabrica = new FabricaWeb();
        const string equivalencia =
            """{"id":7,"claveOrigen":"010000104200","claveAlternativa":"010000104300","justificacion":"Misma indicación","requiereAutorizacionMedica":true,"activa":true}""";
        fabrica.Api.ResponderDatos(HttpMethod.Put, "/api/alternativas-terapeuticas/catalogo/7", "alternativaTerapeutica", equivalencia);
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/alternativas-terapeuticas/catalogo", "alternativaTerapeutica", equivalencia);
        var cliente = await ClienteAsync(fabrica, "farmaceutico");
        Dictionary<string, string> Campos() => new()
        {
            ["Equivalencia.ClaveOrigen"] = "010000104200",
            ["Equivalencia.ClaveAlternativa"] = "010000104300",
            ["Equivalencia.Justificacion"] = "Misma indicación",
            ["Equivalencia.RequiereAutorizacionMedica"] = "true",
            ["Equivalencia.Activa"] = "true"
        };
        const string pagina = "/ValidacionClinica/Alternativas?clave=010000104200";

        var edicion = Campos();
        edicion["Equivalencia.Id"] = "7";
        var respuestaEdicion = await FabricaWeb.EnviarFormularioAsync(cliente, pagina, "Equivalencia", edicion);

        Assert.Equal(HttpStatusCode.Redirect, respuestaEdicion.StatusCode);
        Assert.Single(fabrica.Api.A(HttpMethod.Put, "/api/alternativas-terapeuticas/catalogo/7"));
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/alternativas-terapeuticas/catalogo"));

        var respuestaAlta = await FabricaWeb.EnviarFormularioAsync(cliente, pagina, "Equivalencia", Campos());

        Assert.Equal(HttpStatusCode.Redirect, respuestaAlta.StatusCode);
        Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/alternativas-terapeuticas/catalogo"));
        Assert.Single(fabrica.Api.A(HttpMethod.Put, "/api/alternativas-terapeuticas/catalogo/7"));
    }

    [Fact]
    public async Task Alternativas_ElResponsableNoPuedeProponer()
    {
        using var fabrica = new FabricaWeb();
        var cliente = await ClienteAsync(fabrica, "responsable");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/ValidacionClinica/Alternativas", "Proponer", new()
        {
            ["Propuesta.FolioReceta"] = "FAR-REC-1",
            ["Propuesta.ClaveOrigen"] = "010000104200",
            ["Propuesta.ClaveAlternativa"] = "010000104300"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/AccesoDenegado", respuesta.Headers.Location?.AbsolutePath);
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/alternativas-terapeuticas/propuestas"));
    }

    [Fact]
    public async Task Requerimiento_EnviarMuestraElFolioDelModuloDestino()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, RutaDetalle, "requerimiento", Requerimiento("PENDIENTE", null));
        fabrica.Api.ResponderDatos(HttpMethod.Post, $"{RutaDetalle}/envio", "requerimiento", Requerimiento("ENVIADO", "ALM-SOL-77"));
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Abasto/Requerimiento?folio=FAR-REQ-1", "Enviar", new());

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var destino = WebUtility.HtmlDecode(await cliente.GetStringAsync(respuesta.Headers.Location!.OriginalString));
        Assert.Contains("ALM-SOL-77", destino);
        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, $"{RutaDetalle}/envio")));
        Assert.False(string.IsNullOrWhiteSpace(atributos.GetProperty("personalUuid").GetString()));
    }

    [Fact]
    public async Task Requerimiento_ElFarmaceuticoNoPuedeCambiarElEstado()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, RutaDetalle, "requerimiento", Requerimiento("PENDIENTE", null));
        var cliente = await ClienteAsync(fabrica, "farmaceutico");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Abasto/Requerimiento?folio=FAR-REQ-1", "Estado", new()
        {
            ["Formulario.Estado"] = "CANCELADO"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/AccesoDenegado", respuesta.Headers.Location?.AbsolutePath);
        Assert.Empty(fabrica.Api.A(HttpMethod.Put, $"{RutaDetalle}/estado"));
    }

    [Fact]
    public async Task Requerimiento_ElSeguimientoSoloSeConsultaSiYaSeEnvioAAlmacen()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, RutaDetalle, "requerimiento", Requerimiento("ENVIADO", "ALM-SOL-77"));
        fabrica.Api.ResponderDatos(HttpMethod.Get, $"{RutaDetalle}/seguimiento-almacen", "seguimientoResurtido",
            """{"folioRequerimiento":"FAR-REQ-1","folioAlmacen":"ALM-SOL-77","estadoAlmacen":"SURTIDA","foliosSalida":["ALM-SAL-9"],"recepcionFisicaConfirmada":false,"cantidadDisponible":0,"valesPendientes":[],"consultaSimulada":false}""");
        var cliente = await ClienteAsync(fabrica, "supervisor");
        const string pagina = "/Abasto/Requerimiento?folio=FAR-REQ-1&seguimiento=true";

        var html = await HtmlAsync(await cliente.GetAsync(pagina));

        Assert.Contains("ALM-SAL-9", html);
        Assert.Single(fabrica.Api.A(HttpMethod.Get, $"{RutaDetalle}/seguimiento-almacen"));

        fabrica.Api.ResponderDatos(HttpMethod.Get, RutaDetalle, "requerimiento", Requerimiento("ENVIADO", null));
        await HtmlAsync(await cliente.GetAsync(pagina));

        Assert.Single(fabrica.Api.A(HttpMethod.Get, $"{RutaDetalle}/seguimiento-almacen"));
    }

    [Fact]
    public async Task RecepcionLotes_PartidaIncompleta_NoLlamaALaApi()
    {
        using var fabrica = new FabricaWeb();
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var html = await HtmlAsync(await FabricaWeb.EnviarFormularioAsync(cliente, "/Abasto/RecepcionLotes", null, FormularioRecepcion()));

        Assert.Contains("necesita lote, caducidad y cantidad", html);
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/recepciones-lotes"));
    }

    [Fact]
    public async Task RecepcionLotes_MandaSoloLasPartidasCapturadasYRedirigeAlFolio()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/recepciones-lotes", "recepcionLotes",
            """{"folioRecepcion":"FAR-RCP-PRUEBA","folioSolicitud":"FAR-REQ-1","folioSalida":"ALM-SAL-9","estado":"ACEPTADA","folioActaRechazo":null,"acuseAlmacen":null,"fechaRecepcion":"2026-12-11T10:00:00","partidas":[]}""",
            HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "supervisor");
        var campos = FormularioRecepcion();
        campos["Formulario.Partidas[0].NumeroLote"] = "LOT-NUEVO-1";
        campos["Formulario.Partidas[0].FechaCaducidad"] = "2027-06-30";
        campos["Formulario.Partidas[0].Cantidad"] = "100";
        campos["Formulario.Partidas[0].TemperaturaArriboC"] = "22";

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Abasto/RecepcionLotes", null, campos);

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("folio=FAR-RCP-PRUEBA", respuesta.Headers.Location!.OriginalString);
        var partidas = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/recepciones-lotes"))).GetProperty("partidas");
        var partida = Assert.Single(partidas.EnumerateArray());
        Assert.Equal("2027-06-30", partida.GetProperty("fechaCaducidad").GetString());
        Assert.Equal(100, partida.GetProperty("cantidad").GetInt32());
    }

    [Fact]
    public async Task DespachoEspecializado_SoloElMedioDeContrasteMandaLaFuncionRenal()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/despachos-especializados", "despachoEspecializado",
            Despacho("PENDIENTE"), HttpStatusCode.Created);
        var cliente = await ClienteAsync(fabrica, "farmaceutico");
        Dictionary<string, string> Campos(string tipoInsumo, string clave) => new()
        {
            ["Solicitud.ModuloOrigen"] = "IMG",
            ["Solicitud.FolioReferencia"] = "IMG-2026-1",
            ["Solicitud.PacienteUuid"] = "7f1c2a90-5b3e-4d21-9a8c-0e6f4b2d1a33",
            ["Solicitud.TipoInsumo"] = tipoInsumo,
            ["Solicitud.Prioridad"] = "NORMAL",
            ["Solicitud.ClaveMedicamento"] = clave,
            ["Solicitud.CantidadSolicitada"] = "1",
            ["Solicitud.FuncionRenalValidada"] = "true"
        };
        const string pagina = "/Hospitalizacion/DespachosEspecializados";

        var contraste = await FabricaWeb.EnviarFormularioAsync(cliente, pagina, "Solicitar", Campos("MEDIO_CONTRASTE", "010000412200"));
        var hemoderivado = await FabricaWeb.EnviarFormularioAsync(cliente, pagina, "Solicitar", Campos("HEMODERIVADO_INDUSTRIAL", "010000382000"));

        Assert.Equal(HttpStatusCode.Redirect, contraste.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, hemoderivado.StatusCode);
        var envios = fabrica.Api.A(HttpMethod.Post, "/api/despachos-especializados").Select(Atributos).ToList();
        Assert.Equal(2, envios.Count);
        Assert.True(envios[0].GetProperty("funcionRenalValidada").GetBoolean());
        Assert.False(envios[1].TryGetProperty("funcionRenalValidada", out _));
    }

    [Fact]
    public async Task DespachoEspecializado_ConfirmarSalidaMandaQuienRecibe()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/despachos-especializados/FAR-DE-PRUEBA", "despachoEspecializado",
            Despacho("LISTO_PARA_DESPACHO"));
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/despachos-especializados/FAR-DE-PRUEBA/despachar", "despachoEspecializado",
            """{"folioDespacho":"FAR-DE-PRUEBA","estado":"DESPACHADO","fechaDespacho":"2026-12-11T10:00:00"}""");
        var cliente = await ClienteAsync(fabrica, "auxiliar");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente,
            "/Hospitalizacion/DespachosEspecializados?folio=FAR-DE-PRUEBA", "Despachar", new()
            {
                ["RecibidoPor"] = "Técnico radiólogo"
            });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var atributos = Atributos(Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/despachos-especializados/FAR-DE-PRUEBA/despachar")));
        Assert.Equal("Técnico radiólogo", atributos.GetProperty("recibidoPor").GetString());
    }

    private static string Requerimiento(string estado, string? folioExterno) => JsonSerializer.Serialize(new
    {
        folioRequerimiento = "FAR-REQ-1",
        origen = "STOCK_MINIMO",
        moduloDestino = "ALM",
        prioridad = "NORMAL",
        estado,
        claveMedicamento = "010000010400",
        cantidad = 50,
        motivo = "Stock bajo",
        referencia = (string?)null,
        folioExterno,
        fechaRegistro = "2026-12-10T09:00:00",
        fechaActualizacion = (string?)null,
        historial = Array.Empty<object>()
    });

    private static string Despacho(string estado) => JsonSerializer.Serialize(new
    {
        folioDespacho = "FAR-DE-PRUEBA",
        moduloOrigen = "IMG",
        folioReferencia = "IMG-2026-1",
        tipoInsumo = "MEDIO_CONTRASTE",
        estado,
        numeroLote = (string?)null,
        fechaCaducidad = (string?)null
    });

    private static Dictionary<string, string> FormularioRecepcion() => new()
    {
        ["Formulario.FolioSolicitud"] = "FAR-REQ-1",
        ["Formulario.FolioSalida"] = "ALM-SAL-9",
        ["Formulario.Partidas[0].ClaveMedicamento"] = "010000010400"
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

    private static JsonElement Atributos(PeticionRecibida peticion)
    {
        using var json = JsonDocument.Parse(peticion.Cuerpo!);
        return json.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }
}
