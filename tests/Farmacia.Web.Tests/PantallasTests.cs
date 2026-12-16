using System.Net;
using System.Text.Json;
using Farmacia.Web.Tests.Infraestructura;

namespace Farmacia.Web.Tests;

public sealed class PantallasTests
{
    [Theory]
    [InlineData("auxiliar", "Recepción de lotes", "Bloqueo de lotes")]
    [InlineData("supervisor", "Bloqueo de lotes", "Reacciones adversas (SRAM)")]
    [InlineData("responsable", "Libro de narcóticos", "Cadena de frío")]
    [InlineData("farmaceutico", "Reacciones adversas (SRAM)", "Libro de narcóticos")]
    public async Task ElInicioMuestraSoloLasPantallasDelRol(string usuario, string visible, string oculta)
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, usuario);

        var inicio = WebUtility.HtmlDecode(await cliente.GetStringAsync("/"));

        Assert.Contains(visible, inicio);
        Assert.DoesNotContain(oculta, inicio);
    }

    /// <summary>
    /// Lo que un rol no puede usar no se le muestra: ni en el menú ni escribiendo la dirección. La pantalla de otro rol
    /// responde igual que una que no existe, sin decirle que existe pero no tiene permiso.
    /// </summary>
    [Theory]
    [InlineData("auxiliar", "/Inventario/BloqueoLotes")]
    [InlineData("farmaceutico", "/Controlados/LibroControl")]
    [InlineData("responsable", "/Dispensacion/Ventanilla")]
    [InlineData("supervisor", "/Farmacovigilancia/ReaccionesAdversas")]
    public async Task PantallaDeOtroRol_RespondeComoSiNoExistiera(string usuario, string pantalla)
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, usuario);

        var ajena = await cliente.GetAsync(pantalla);
        var inexistente = await cliente.GetAsync("/NoExiste");
        var htmlAjena = WebUtility.HtmlDecode(await ajena.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Contains("No encontramos esta página", htmlAjena);
        Assert.DoesNotContain("No tienes acceso", htmlAjena);
        Assert.DoesNotContain("permiso", htmlAjena, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(pantalla, htmlAjena);
    }

    [Fact]
    public async Task SemaforoDeCaducidades_MuestraLosLotesDeLaApiYMandaElTokenDeLaSesion()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/caducidades/semaforo", "semaforoCaducidades", """
            [{"claveMedicamento":"010000104200","nombreGenerico":"Metformina","numeroLote":"LOT-MET-PRUEBA","fechaCaducidad":"2027-01-15",
              "diasParaCaducar":36,"color":"ROJO","almacen":"Farmacia Central","ubicacionFisica":"Anaquel A-01","cantidadExistente":60,"cantidadDisponible":55}]
            """);
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "supervisor");

        var pagina = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Inventario/Caducidades?color=ROJO"));

        Assert.Contains("LOT-MET-PRUEBA", pagina);
        Assert.Contains("15/01/2027", pagina);
        var consulta = Assert.Single(fabrica.Api.A(HttpMethod.Get, "/api/caducidades/semaforo"));
        Assert.Equal($"Bearer {ApiFalsa.TokenDePrueba}", consulta.Autorizacion);
    }

    [Fact]
    public async Task RegistrarSram_EnviaElCuerpoConElFormatoDelContratoYAbreElFolio()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/reacciones-adversas", "reaccionAdversa",
            """{"folioSram":"FAR-SRAM-PRUEBA-1","estado":"EN_EVALUACION"}""", HttpStatusCode.Created);
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Farmacovigilancia/ReaccionesAdversas", "Registrar", new()
        {
            ["Registro.PacienteUuid"] = "33333333-3333-4333-8333-333333333333",
            ["Registro.ClaveMedicamento"] = "010000010400",
            ["Registro.Gravedad"] = "MODERADA",
            ["Registro.DescripcionClinica"] = "Urticaria generalizada",
            ["Registro.FechaIncidente"] = "2026-12-10T08:30"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("folio=FAR-SRAM-PRUEBA-1", respuesta.Headers.Location?.ToString());

        var envio = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/reacciones-adversas"));
        using var json = JsonDocument.Parse(envio.Cuerpo!);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal("reaccionAdversa", data.GetProperty("type").GetString());
        var atributos = data.GetProperty("attributes");
        Assert.Equal("FAR", atributos.GetProperty("moduloOrigen").GetString());
        Assert.Equal("010000010400", atributos.GetProperty("claveMedicamento").GetString());
        Assert.Equal("2026-12-10T08:30:00", atributos.GetProperty("fechaIncidente").GetString());
        Assert.Equal("afcfc87c-6389-4d72-8916-a13ec498d5b3", atributos.GetProperty("personalUuid").GetString());
        var folioReferencia = atributos.GetProperty("folioReferencia").GetString()!;
        Assert.StartsWith("FAR-WEB-", folioReferencia);
        Assert.True(folioReferencia.Length <= 30);
        Assert.False(atributos.TryGetProperty("numeroLote", out _)); // Los campos vacíos no se mandan.
    }

    [Fact]
    public async Task FormularioIncompleto_NoLlamaALaApiYExplicaQueFalta()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "supervisor");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/BajasTecnicas", null, new()
        {
            ["Formulario.ClaveMedicamento"] = "010000104200"
        });

        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());
        Assert.Contains("Escribe el número de lote.", html);
        Assert.Contains("Elige el motivo.", html);
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/bajas-tecnicas"));
    }

    [Fact]
    public async Task ErrorDeLaApi_SeMuestraConSuDetalle()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.Responder(HttpMethod.Post, "/api/libro-control/asientos", HttpStatusCode.Conflict,
            """{"errors":[{"code":"SALDO_INSUFICIENTE","title":"Conflict","detail":"El movimiento dejaría el saldo del lote en negativo.","status":409}]}""");
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "responsable");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Controlados/LibroControl", null, new()
        {
            ["Formulario.ClaveMedicamento"] = "010000210200",
            ["Formulario.NumeroLote"] = "LOT-MOR-2026A",
            ["Formulario.TipoRegistro"] = "AJUSTE",
            ["Formulario.Sentido"] = "NEGATIVO",
            ["Formulario.Cantidad"] = "500"
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("El movimiento dejaría el saldo del lote en negativo.", WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task AjustePosologicoSinLaboratorios_NoDiceQueLaDosisEstaBien()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.Responder(HttpMethod.Post, "/api/validacion-clinica/ajuste-posologico", HttpStatusCode.OK,
            """{"data":{"type":"ajustePosologico","attributes":{"folioAjuste":null,"folioReceta":"FAR-REC-1","estado":"SIN_DATOS","origenLaboratorios":"EXPEDIENTE","funcionRenal":"SIN_DATOS","funcionHepatica":"SIN_DATOS","laboratorios":null,"sugerencias":[],"fechaEvaluacion":"2026-12-10T10:00:00"}}}""");
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/ValidacionClinica/AjustePosologico", "Evaluar", new()
        {
            ["Formulario.FolioReceta"] = "FAR-REC-1"
        });

        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());
        Assert.Contains("No hay laboratorios para evaluar la dosis.", html);
        Assert.DoesNotContain("No hace falta ajustar la dosis.", html);
    }

    [Fact]
    public async Task TokenVencido_CierraLaSesionYMandaAlLogin()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.Responder(HttpMethod.Get, "/api/caducidades/semaforo", HttpStatusCode.Unauthorized,
            """{"errors":[{"code":"NO_AUTENTICADO","detail":"Token JWT ausente, expirado o inválido.","status":401}]}""");
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "supervisor");

        var respuesta = await cliente.GetAsync("/Inventario/Caducidades");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var destino = respuesta.Headers.Location?.ToString() ?? string.Empty;
        Assert.Contains("/Login", destino);
        Assert.Contains("expirada=True", destino);

        var despues = await cliente.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, despues.StatusCode);
    }

    [Fact]
    public async Task ApiCaida_LaPaginaCargaYAvisaQueNoHayConexion()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");
        fabrica.Api.Fallar(HttpMethod.Get, "/api/requerimientos");

        var respuesta = await cliente.GetAsync("/Abasto/Requerimientos");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("No se pudo conectar con la API de Farmacia", WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
    }
}
