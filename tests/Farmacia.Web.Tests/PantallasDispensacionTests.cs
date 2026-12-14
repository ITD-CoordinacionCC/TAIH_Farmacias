using System.Net;
using System.Text.Json;
using Farmacia.Web.Tests.Infraestructura;

namespace Farmacia.Web.Tests;

public sealed class PantallasDispensacionTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task MenuDeDispensacion_MuestraCduDelUnoAlDiezYRestringePorRol()
    {
        using var fabrica = new FabricaWeb();

        var auxiliar = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(auxiliar, "auxiliar");
        var inicioAux = WebUtility.HtmlDecode(await auxiliar.GetStringAsync("/"));

        Assert.Contains("Vigencia de derechos", inicioAux);
        Assert.Contains("Recetas y ventanilla", inicioAux);
        Assert.Contains("Recetas resurtibles", inicioAux);
        Assert.Contains("Vales por desabasto", inicioAux);
        Assert.Contains("Urgencias (Carro rojo)", inicioAux);
        Assert.Contains("SDU y kits quirúrgicos", inicioAux);
        Assert.Contains("Devoluciones", inicioAux);
        Assert.Contains("Interacciones y duplicidades", inicioAux);

        var responsable = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(responsable, "responsable");

        var accesoVentanilla = await responsable.GetAsync("/Dispensacion/Ventanilla");
        Assert.Equal(HttpStatusCode.Redirect, accesoVentanilla.StatusCode);
        Assert.Equal("/AccesoDenegado", accesoVentanilla.Headers.Location?.AbsolutePath);

        var accesoInteracciones = await responsable.GetAsync("/ValidacionClinica/Interacciones");
        Assert.Equal(HttpStatusCode.OK, accesoInteracciones.StatusCode);
    }

    [Fact]
    public async Task Derechos_ValidaPacienteYEnviaElFormatoDelContrato()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/derechos/validar",
            "derechoPaciente",
            """
            {
              "pacienteUuid": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "numeroCedula": "TS-2026-00412",
              "nssCurp": null,
              "vigente": true,
              "resultado": "VIGENTE_DEFINITIVO",
              "tipoCobertura": "DEFINITIVA",
              "fechaVencimiento": null,
              "fechaValidacion": "2026-12-10T18:00:00"
            }
            """);

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var respuesta = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Dispensacion/Derechos",
            null,
            new()
            {
                ["Formulario.PacienteUuid"] = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                ["Formulario.NumeroCedulaTrabajoSocial"] = "TS-2026-00412"
            });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());
        Assert.Contains("Vigente definitivo", html);
        Assert.Contains("TS-2026-00412", html);
        Assert.Contains("/Dispensacion/Ventanilla?pacienteUuid=3fa85f64-5717-4562-b3fc-2c963f66afa6", html);

        var pedido = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/derechos/validar"));
        Assert.StartsWith("Bearer ", pedido.Autorizacion);
        using var doc = JsonDocument.Parse(pedido.Cuerpo!);
        var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("3fa85f64-5717-4562-b3fc-2c963f66afa6", attrs.GetProperty("pacienteUuid").GetString());
        Assert.Equal("TS-2026-00412", attrs.GetProperty("numeroCedulaTrabajoSocial").GetString());
    }

    [Fact]
    public async Task Ventanilla_RecibeRecetaConsultaExistenciaYConfirmaEntregaFisica()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/recetas",
            "receta",
            """
            {
              "folioReceta": "FAR-REC-901",
              "estado": "PARCIAL_CON_VALE",
              "foliosVales": ["FAR-VAL-001"],
              "observacionesClinicas": ["Duplicidad detectada con PARACETAMOL"],
              "motivoRechazo": null
            }
            """,
            HttpStatusCode.Created);

        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/recetas/FAR-REC-901",
            "receta",
            """
            {
              "folioReceta": "FAR-REC-901",
              "moduloOrigen": "CE",
              "folioReferencia": "CE-2026-901",
              "pacienteUuid": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "estado": "PARCIAL_CON_VALE",
              "entregasAutorizadas": 0,
              "entregasRealizadas": 0,
              "saldoPiezasRestante": 4,
              "vales": [
                {
                  "folioVale": "FAR-VAL-001",
                  "claveMedicamento": "010000010400",
                  "cantidadPendiente": 2,
                  "estado": "PENDIENTE",
                  "fechaVigencia": "2026-12-20T18:00:00"
                }
              ],
              "fechaActualizacion": "2026-12-10T18:00:00"
            }
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/recetas/FAR-REC-901/entregar",
            "entregaReceta",
            """
            {
              "folioReceta": "FAR-REC-901",
              "estadoReceta": "PARCIAL_CON_VALE",
              "estadoDispensacion": "PARCIAL",
              "piezasEntregadas": 2,
              "fechaEntrega": "2026-12-10T18:05:00"
            }
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/existencias",
            "existencia",
            """
            {
              "claveMedicamento": "010000010400",
              "disponible": true,
              "cantidadDisponible": 48,
              "alternativas": []
            }
            """);

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var registro = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Dispensacion/Ventanilla",
            "Registrar",
            new()
            {
                ["NuevaReceta.ModuloOrigen"] = "CE",
                ["NuevaReceta.FolioReferencia"] = "CE-2026-901",
                ["NuevaReceta.PacienteUuid"] = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                ["NuevaReceta.MedicoPersonalUuid"] = "22222222-2222-4222-8222-222222222222",
                ["NuevaReceta.CedulaMedico"] = "12345678",
                ["NuevaReceta.TipoReceta"] = "ORDINARIA",
                ["NuevaReceta.Partidas[0].ClaveMedicamento"] = "010000010400",
                ["NuevaReceta.Partidas[0].Dosis"] = "500 mg",
                ["NuevaReceta.Partidas[0].ViaAdministracion"] = "ORAL",
                ["NuevaReceta.Partidas[0].CantidadSolicitada"] = "4"
            });

        Assert.Equal(HttpStatusCode.Redirect, registro.StatusCode);
        Assert.Equal("/Dispensacion/Ventanilla?folio=FAR-REC-901", registro.Headers.Location?.OriginalString);

        var detalleHtml = WebUtility.HtmlDecode(await cliente.GetStringAsync(registro.Headers.Location!.OriginalString));
        Assert.Contains("FAR-REC-901", detalleHtml);
        Assert.Contains("FAR-VAL-001", detalleHtml);
        Assert.Contains("Duplicidad detectada con PARACETAMOL", detalleHtml);

        var entrega = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Dispensacion/Ventanilla",
            "Entregar",
            new()
            {
                ["folio"] = "FAR-REC-901",
                ["Entrega.Observaciones"] = "Recoge familiar con INE"
            });

        Assert.Equal(HttpStatusCode.Redirect, entrega.StatusCode);
        var pedidoEntrega = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/recetas/FAR-REC-901/entregar"));
        Assert.Contains("Recoge familiar con INE", pedidoEntrega.Cuerpo!);

        var stockHtml = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Dispensacion/Ventanilla?claveExistencia=010000010400"));
        Assert.Contains("48 piezas disponibles", stockHtml);
    }

    [Fact]
    public async Task Resurtibles_MuestraAvanceYRegistraEntregaPeriodica()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/resurtibles/FAR-REC-CRON-1",
            "resurtible",
            """
            {
              "folioReceta": "FAR-REC-CRON-1",
              "pacienteUuid": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "estado": "EN_PROGRESO",
              "esResurtible": true,
              "entregasAutorizadas": 6,
              "entregasRealizadas": 2,
              "entregasRestantes": 4,
              "agotada": false,
              "fechaVigencia": "2027-06-10T18:00:00",
              "partidas": [
                {
                  "claveMedicamento": "010000516500",
                  "denominacionGenerica": "METFORMINA 850 MG",
                  "cantidadPorEntrega": 2,
                  "cantidadDispensadaAcumulada": 4
                }
              ]
            }
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/resurtibles/FAR-REC-CRON-1/entregas",
            "entregaResurtible",
            """
            {
              "folioReceta": "FAR-REC-CRON-1",
              "estado": "EN_PROGRESO",
              "entregaNumero": 3,
              "entregasAutorizadas": 6,
              "entregasRestantes": 3,
              "agotada": false,
              "foliosVales": [],
              "fechaEntrega": "2026-12-10T18:15:00"
            }
            """);

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var consultaHtml = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Dispensacion/Resurtibles?folio=FAR-REC-CRON-1"));
        Assert.Contains("METFORMINA 850 MG", consultaHtml);
        Assert.Contains("2 de 6", consultaHtml);

        var entrega = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Dispensacion/Resurtibles",
            "Entregar",
            new() { ["folio"] = "FAR-REC-CRON-1" });

        Assert.Equal(HttpStatusCode.Redirect, entrega.StatusCode);
        Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/resurtibles/FAR-REC-CRON-1/entregas"));
    }

    [Fact]
    public async Task Vales_BuscaValePorFolioYEjecutaCanjeTotal()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/vales/FAR-VAL-77",
            "vale",
            """
            {
              "folioVale": "FAR-VAL-77",
              "codigoBarras": "750999000077",
              "folioReceta": "FAR-REC-77",
              "claveMedicamento": "010000010400",
              "denominacionGenerica": "PARACETAMOL 500 MG",
              "cantidadPendiente": 10,
              "estado": "PENDIENTE",
              "fechaEmision": "2026-12-09T10:00:00",
              "fechaVigencia": "2026-12-24T10:00:00",
              "vencido": false
            }
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/vales/FAR-VAL-77/canjear",
            "canjeVale",
            """
            {
              "folioVale": "FAR-VAL-77",
              "estadoVale": "CANJEADO",
              "folioReceta": "FAR-REC-77",
              "estadoReceta": "ENTREGADA",
              "cantidadEntregada": 10,
              "cantidadRestantePendiente": 0,
              "fechaCanje": "2026-12-10T18:20:00"
            }
            """);

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var vista = WebUtility.HtmlDecode(await cliente.GetStringAsync("/Dispensacion/Vales?folio=FAR-VAL-77"));
        Assert.Contains("PARACETAMOL 500 MG", vista);
        Assert.Contains("750999000077", vista);

        var canje = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Dispensacion/Vales",
            "Canjear",
            new()
            {
                ["folio"] = "FAR-VAL-77",
                ["Canje.CantidadAEntregar"] = "10"
            });

        Assert.Equal(HttpStatusCode.Redirect, canje.StatusCode);
        var pedido = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/vales/FAR-VAL-77/canjear"));
        using var doc = JsonDocument.Parse(pedido.Cuerpo!);
        Assert.Equal(10, doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("cantidadAEntregar").GetInt32());
    }

    [Fact]
    public async Task Hospitalizacion_UrgenciasStatYDespachosSduQx_EnvianLosDatosAlContrato()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/solicitudes-urgentes",
            "solicitudUrgente",
            """{ "folioDespacho": "FAR-DSP-URG-1", "estado": "DESPACHADO" }""",
            HttpStatusCode.Created);

        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/despachos-hospitalarios/FAR-DSP-URG-1",
            "despachoHospitalario",
            """
            {
              "folioDespacho": "FAR-DSP-URG-1",
              "moduloOrigen": "URG",
              "folioReferencia": "URG-CHOQUE-01",
              "tipoDespacho": "CARRO_PARO_STAT",
              "estado": "DESPACHADO",
              "fechaDespacho": "2026-12-10T18:25:00"
            }
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/despachos-hospitalarios",
            "despachoHospitalario",
            """{ "folioDespacho": "FAR-DSP-QX-1", "estado": "PREPARANDO", "observacionesClinicas": [] }""",
            HttpStatusCode.Created);

        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/despachos-hospitalarios/FAR-DSP-QX-1",
            "despachoHospitalario",
            """
            {
              "folioDespacho": "FAR-DSP-QX-1",
              "moduloOrigen": "QX",
              "folioReferencia": "QX-2026-12",
              "tipoDespacho": "KIT_QUIRURGICO",
              "estado": "LISTO_PARA_ENTREGA",
              "fechaDespacho": "2026-12-10T18:30:00"
            }
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/despachos-hospitalarios/FAR-DSP-QX-1/despachar",
            "despachoHospitalario",
            """{ "folioDespacho": "FAR-DSP-QX-1", "estado": "DESPACHADO", "fechaDespacho": "2026-12-10T18:35:00" }""");

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        var stat = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Hospitalizacion/UrgenciasStat",
            null,
            new()
            {
                ["Formulario.ModuloOrigen"] = "URG",
                ["Formulario.Prioridad"] = "URGENTE",
                ["Formulario.UbicacionDestino"] = "CARRO_ROJO_URG",
                ["Formulario.FolioReferencia"] = "URG-CHOQUE-01",
                ["Formulario.Partidas[0].ClaveMedicamento"] = "010000062200",
                ["Formulario.Partidas[0].CantidadSolicitada"] = "2"
            });

        Assert.Equal(HttpStatusCode.Redirect, stat.StatusCode);
        Assert.Equal("/Hospitalizacion/UrgenciasStat?folio=FAR-DSP-URG-1", stat.Headers.Location?.OriginalString);

        var statHtml = WebUtility.HtmlDecode(await cliente.GetStringAsync(stat.Headers.Location!.OriginalString));
        Assert.Contains("FAR-DSP-URG-1", statHtml);
        Assert.Contains("Carro paro stat", statHtml);

        var solicitudSdu = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Hospitalizacion/DespachosHospitalarios",
            "Solicitar",
            new()
            {
                ["Formulario.ModuloOrigen"] = "QX",
                ["Formulario.TipoDespacho"] = "KIT_QUIRURGICO",
                ["Formulario.CamaOSala"] = "SALA-02",
                ["Formulario.PacienteUuid"] = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                ["Formulario.FolioReferencia"] = "QX-2026-12",
                ["Formulario.TipoIntervencion"] = "Cirugía programada",
                ["Formulario.AnestesiologoUuid"] = "22222222-2222-4222-8222-222222222222",
                ["Formulario.Partidas[0].ClaveMedicamento"] = "010000010400",
                ["Formulario.Partidas[0].Dosis"] = "1 g",
                ["Formulario.Partidas[0].ViaAdministracion"] = "INTRAVENOSA",
                ["Formulario.Partidas[0].CantidadSolicitada"] = "1"
            });

        Assert.Equal(HttpStatusCode.Redirect, solicitudSdu.StatusCode);
        Assert.Equal("/Hospitalizacion/DespachosHospitalarios?folio=FAR-DSP-QX-1", solicitudSdu.Headers.Location?.OriginalString);

        var salida = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Hospitalizacion/DespachosHospitalarios",
            "Despachar",
            new()
            {
                ["folio"] = "FAR-DSP-QX-1",
                ["Salida.RecibidoPor"] = "Enfermería Quirófano 2"
            });

        Assert.Equal(HttpStatusCode.Redirect, salida.StatusCode);
        var pedidoDespacho = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/despachos-hospitalarios/FAR-DSP-QX-1/despachar"));
        Assert.Contains("Enfermería Quirófano 2", JsonSerializer.Deserialize<JsonElement>(pedidoDespacho.Cuerpo!, Json).GetProperty("data").GetProperty("attributes").GetProperty("recibidoPor").GetString());
    }

    [Fact]
    public async Task Devoluciones_RegistraConciliacionYCondicionDeEmpaque()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/devoluciones",
            "devolucionMedicacion",
            """{ "folioDevolucion": "FAR-DEV-55", "estado": "CONCILIADA_REINGRESO" }""",
            HttpStatusCode.Created);

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        var resp = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/Hospitalizacion/Devoluciones",
            null,
            new()
            {
                ["Formulario.ModuloOrigen"] = "HOS",
                ["Formulario.Motivo"] = "Alta hospitalaria anticipada",
                ["Formulario.Partidas[0].ClaveMedicamento"] = "010000010400",
                ["Formulario.Partidas[0].NumeroLote"] = "LOT-2026-A",
                ["Formulario.Partidas[0].Condicion"] = "INTEGRO",
                ["Formulario.Partidas[0].CantidadDevuelta"] = "4"
            });

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var html = WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
        Assert.Contains("FAR-DEV-55", html);
        Assert.Contains("Conciliada reingreso", html);

        var pedido = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/devoluciones"));
        using var doc = JsonDocument.Parse(pedido.Cuerpo!);
        var partida = doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("partidas")[0];
        Assert.True(partida.GetProperty("empaqueIntegro").GetBoolean());
        Assert.Equal("INTEGRO", partida.GetProperty("condicion").GetString());
    }

    [Fact]
    public async Task Interacciones_EvaluaReglasMuestraAlertasEHistorial()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/validacion-clinica/reglas-interacciones",
            "reglasInteraccion",
            """
            [
              {
                "claveMedicamentoA": "010000062200",
                "nombreMedicamentoA": "LOSARTAN",
                "claveMedicamentoB": "010000061100",
                "nombreMedicamentoB": "ESPIRONOLACTONA",
                "severidad": "MAYOR",
                "descripcion": "Riesgo de hiperkalemia",
                "recomendacion": "Vigilar potasio sérico",
                "activa": true
              }
            ]
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Get,
            "/api/validacion-clinica/evaluaciones/FAR-REC-500",
            "evaluacionesClinicas",
            """
            [
              {
                "folioReceta": "FAR-REC-500",
                "pacienteUuid": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                "resultado": "CON_ALERTAS",
                "interaccionesDetectadas": true,
                "duplicidadesDetectadas": false,
                "observaciones": "Hiperkalemia potencial",
                "evaluadoPor": "afcfc87c-6389-4d72-8916-a13ec498d5b3",
                "fechaEvaluacion": "2026-12-10T18:40:00"
              }
            ]
            """);

        fabrica.Api.ResponderDatos(
            HttpMethod.Post,
            "/api/validacion-clinica/interacciones",
            "evaluacionClinica",
            """
            {
              "pacienteUuid": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "folioReceta": "FAR-REC-500",
              "resultado": "CON_ALERTAS",
              "tieneAlertas": true,
              "interacciones": [
                {
                  "claveMedicamentoA": "010000062200",
                  "nombreMedicamentoA": "LOSARTAN",
                  "claveMedicamentoB": "010000061100",
                  "nombreMedicamentoB": "ESPIRONOLACTONA",
                  "severidad": "CONTRAINDICADA",
                  "descripcion": "Hiperkalemia grave",
                  "recomendacion": "Sustituir esquema",
                  "origenComparacion": "MISMA_RECETA"
                }
              ],
              "duplicidades": [
                {
                  "claveMedicamento": "010000062200",
                  "nombreMedicamento": "LOSARTAN",
                  "origenDuplicidad": "TRATAMIENTO_ACTIVO",
                  "folioRecetaPrevia": "FAR-REC-490"
                }
              ],
              "observacionesClinicas": ["Revisar potasio antes de dispensar"],
              "fechaEvaluacion": "2026-12-10T18:45:00"
            }
            """);

        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        var resp = await FabricaWeb.EnviarFormularioAsync(
            cliente,
            "/ValidacionClinica/Interacciones",
            null,
            new()
            {
                ["Formulario.PacienteUuid"] = "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                ["Formulario.FolioReceta"] = "FAR-REC-500",
                ["Formulario.Partidas[0].ClaveMedicamento"] = "010000062200",
                ["Formulario.Partidas[1].ClaveMedicamento"] = "010000061100"
            });

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var html = WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
        Assert.Contains("Hiperkalemia grave", html);
        Assert.Contains("FAR-REC-490", html);
        Assert.Contains("Riesgo de hiperkalemia", html);
        Assert.Contains("Hiperkalemia potencial", html);

        var pedido = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/validacion-clinica/interacciones"));
        using var doc = JsonDocument.Parse(pedido.Cuerpo!);
        var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal(2, attrs.GetProperty("partidas").GetArrayLength());
    }
}
