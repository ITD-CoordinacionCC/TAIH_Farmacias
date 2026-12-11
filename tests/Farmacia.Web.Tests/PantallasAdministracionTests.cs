using System.Net;
using System.Text.Json;
using Farmacia.Web.Tests.Infraestructura;

namespace Farmacia.Web.Tests;

/// <summary>Catálogo, reglas clínicas, auditoría, traspasos y bitácora de envíos.</summary>
public sealed class PantallasAdministracionTests
{
    [Theory]
    [InlineData("auxiliar", "Traspasos y carros rojos", "Auditoría física")]
    [InlineData("farmaceutico", "Reglas clínicas", "Auditoría física")]
    [InlineData("responsable", "Administrar catálogo", "Bitácora de envíos")]
    [InlineData("supervisor", "Auditoría física", "Administrar catálogo")]
    public async Task ElMenuIncluyeLasPantallasNuevasSegunElRol(string usuario, string visible, string oculta)
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, usuario);

        var inicio = WebUtility.HtmlDecode(await cliente.GetStringAsync("/"));

        Assert.Contains(visible, inicio);
        Assert.DoesNotContain(oculta, inicio);
    }

    [Fact]
    public async Task Traspaso_MandaClaveLoteYNombresDeAlmacenSinIdentificadoresInternos()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/traspasos-internos", "transferencia",
            """{"folio":"FAR-TRF-PRUEBA","loteId":3,"almacenOrigenId":1,"almacenDestinoId":2,"cantidad":10,"esRepetida":false}""", HttpStatusCode.Created);
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/Traspasos", "Traspaso", new()
        {
            ["Traspaso.ClaveMedicamento"] = "010000010400",
            ["Traspaso.NumeroLote"] = "LOT-PAR-2026A",
            ["Traspaso.AlmacenOrigen"] = "Farmacia Central",
            ["Traspaso.AlmacenDestino"] = "Subalmacén Urgencias",
            ["Traspaso.Cantidad"] = "10"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var envio = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/traspasos-internos"));
        using var json = JsonDocument.Parse(envio.Cuerpo!);
        var atributos = json.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("LOT-PAR-2026A", atributos.GetProperty("numeroLote").GetString());
        Assert.Equal("Subalmacén Urgencias", atributos.GetProperty("almacenDestino").GetString());
        Assert.StartsWith("FAR-WEB-TRA-", atributos.GetProperty("referenciaUnica").GetString());
        Assert.False(atributos.TryGetProperty("loteId", out _));
    }

    [Fact]
    public async Task Traspaso_MismoOrigenYDestino_NoLlamaALaApi()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/Traspasos", "Traspaso", new()
        {
            ["Traspaso.ClaveMedicamento"] = "010000010400",
            ["Traspaso.NumeroLote"] = "LOT-PAR-2026A",
            ["Traspaso.AlmacenOrigen"] = "Farmacia Central",
            ["Traspaso.AlmacenDestino"] = "Farmacia Central",
            ["Traspaso.Cantidad"] = "1"
        });

        Assert.Contains("deben ser distintos", WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/traspasos-internos"));
    }

    [Fact]
    public async Task Auditoria_SoloMandaLosRenglonesQueFaltanAunqueNoSeanLosPrimeros()
    {
        using var fabrica = new FabricaWeb();
        const string hoja = """
            {"folio":"FAR-AUD-PRUEBA","almacenId":1,"estado":"ABIERTA","renglones":[
              {"detalleId":11,"claveMedicamento":"010000104200","denominacion":"Metformina","numeroLote":"A","fechaCaducidad":"2027-01-01","ubicacionFisica":"A-01","cantidadFisica":60,"diferencia":0},
              {"detalleId":12,"claveMedicamento":"010000010400","denominacion":"Paracetamol","numeroLote":"B","fechaCaducidad":"2027-01-01","ubicacionFisica":"A-02","cantidadFisica":null,"diferencia":null}]}
            """;
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/auditorias-inventario/FAR-AUD-PRUEBA", "hojaAuditoria", hoja);
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/auditorias-inventario/FAR-AUD-PRUEBA/conteos", "hojaAuditoria", hoja);
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "supervisor");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Inventario/Auditorias?folio=FAR-AUD-PRUEBA", "Conteos", new()
        {
            ["Conteos.Index"] = "1",
            ["Conteos[1].DetalleId"] = "12",
            ["Conteos[1].CantidadFisica"] = "195",
            ["Conteos[1].Justificacion"] = "Merma"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var envio = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/auditorias-inventario/FAR-AUD-PRUEBA/conteos"));
        using var json = JsonDocument.Parse(envio.Cuerpo!);
        var conteo = Assert.Single(json.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("conteos").EnumerateArray());
        Assert.Equal(12, conteo.GetProperty("detalleId").GetInt64());
        Assert.Equal(195, conteo.GetProperty("cantidadFisica").GetInt32());
    }

    [Fact]
    public async Task ReglasClinicas_ElFarmaceuticoEditaConPutYElSupervisorSoloConsulta()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/validacion-clinica/reglas-interacciones", "reglasInteracciones", """
            [{"id":7,"claveMedicamentoA":"010000104200","nombreMedicamentoA":"Metformina","claveMedicamentoB":"010000412200",
              "nombreMedicamentoB":"Iohexol","severidad":"GRAVE","descripcion":"Acidosis láctica","recomendacion":null,"activa":true}]
            """);
        var farmaceutico = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(farmaceutico, "farmaceutico");
        var supervisor = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(supervisor, "supervisor");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(farmaceutico, "/ValidacionClinica/ReglasClinicas?tipo=interacciones&editar=7", "Interaccion", new()
        {
            ["Interaccion.Id"] = "7",
            ["Interaccion.ClaveA"] = "010000104200",
            ["Interaccion.ClaveB"] = "010000412200",
            ["Interaccion.Severidad"] = "CONTRAINDICADA",
            ["Interaccion.Descripcion"] = "Acidosis láctica",
            ["Interaccion.Activa"] = "true"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var envio = Assert.Single(fabrica.Api.A(HttpMethod.Put, "/api/validacion-clinica/reglas-interacciones/7"));
        Assert.Contains("\"severidad\":\"CONTRAINDICADA\"", envio.Cuerpo);

        var vista = await supervisor.GetStringAsync("/ValidacionClinica/ReglasClinicas");
        Assert.Contains("Acidosis", WebUtility.HtmlDecode(vista));
        Assert.DoesNotContain("handler=Interaccion", vista);
    }

    [Fact]
    public async Task AdministrarCatalogo_EditaConPutYMandaLasViasComoLista()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(HttpMethod.Put, "/api/medicamentos/5", "medicamento", """
            {"id":5,"claveInstitucional":"010000104200","denominacionGenerica":"Metformina","concentracion":"850 mg","presentacion":"Caja",
             "viasAdministracion":["ORAL"],"grupoTerapeutico":null,"fraccionControlada":null,"requiereRedFria":false,"altoRiesgo":false,"activo":true,"creado":false}
            """);
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        var respuesta = await cliente.PostAsync("/Inventario/AdministrarCatalogo", new FormUrlEncodedContent(
        [
            new("__RequestVerificationToken", await FabricaWeb.TokenAntifalsificacionAsync(cliente, "/Inventario/AdministrarCatalogo")),
            new("Formulario.Id", "5"),
            new("Formulario.ClaveInstitucional", "010000104200"),
            new("Formulario.DenominacionGenerica", "Metformina"),
            new("Formulario.Concentracion", "850 mg"),
            new("Formulario.Presentacion", "Caja"),
            new("Formulario.Vias", "ORAL"),
            new("Formulario.Vias", "SUBCUTANEA"),
            new("Formulario.Activo", "true")
        ]));

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var envio = Assert.Single(fabrica.Api.A(HttpMethod.Put, "/api/medicamentos/5"));
        Assert.Contains("\"viasAdministracion\":[\"ORAL\",\"SUBCUTANEA\"]", envio.Cuerpo);
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/medicamentos"));
    }

    [Fact]
    public async Task BitacoraEnvios_MarcarEnTransitoConservaElFolio()
    {
        using var fabrica = new FabricaWeb();
        const string envio = """{"folio":"FAR-ENV-1","moduloDestino":"URG","tipoEnvio":"CARRO_ROJO","estado":"PENDIENTE","acuse":false,"acusePor":null,"fechaAcuse":null,"historial":[]}""";
        fabrica.Api.ResponderDatos(HttpMethod.Get, "/api/bitacora-envios/FAR-ENV-1", "envio", envio);
        fabrica.Api.ResponderDatos(HttpMethod.Post, "/api/bitacora-envios/FAR-ENV-1/transito", "envio", envio);
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var pagina = await cliente.GetStringAsync("/Abasto/BitacoraEnvios?folio=FAR-ENV-1");
        Assert.Contains("handler=Transito", pagina);
        Assert.Contains("folio=FAR-ENV-1&amp;handler=Transito", pagina);

        var respuesta = await FabricaWeb.EnviarFormularioAsync(cliente, "/Abasto/BitacoraEnvios?folio=FAR-ENV-1", "Transito", new()
        {
            ["Movimiento.Observaciones"] = "Sale en carrito"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var movimiento = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/bitacora-envios/FAR-ENV-1/transito"));
        Assert.Contains("Auxiliar de farmacia (prueba)", movimiento.Cuerpo);
    }
}
