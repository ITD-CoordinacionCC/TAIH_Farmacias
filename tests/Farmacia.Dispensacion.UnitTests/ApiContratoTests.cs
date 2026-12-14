using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class ApiContratoTests
{
    private static WebApplicationFactory<Program> CrearFactory(string dbName) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = dbName,
                    ["Jwt:Llave"] = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars",
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado"
                });
            });
        });

    [Fact]
    public async Task Existencias_SinToken_Retorna401ConFormatoErrorsDelContrato()
    {
        await using var factory = CrearFactory($"ApiAuth401_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var resp = await client.GetAsync("/api/existencias?claveMedicamento=010000104200");

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        using var json = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        Assert.True(json.RootElement.TryGetProperty("errors", out var errors));
        Assert.Equal("NO_AUTENTICADO", errors[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task FlujoCompleto_TokenJwtConsultaExistenciasYRecibirRecetaIdempotente_CumpleContrato()
    {
        await using var factory = CrearFactory($"ApiFlujo_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        // 1. Obtener token según Sección 4 de CONTRATO-HOSPITAL.md
        var tokenReq = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "consulta-externa",
            ["client_secret"] = "secreto-demo",
            ["rol"] = "SERVICIO"
        });

        var tokenResp = await client.PostAsync("/api/auth/token", tokenReq);
        Assert.Equal(HttpStatusCode.OK, tokenResp.StatusCode);

        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 2. Consultar existencias (FAR-2)
        var stockResp = await client.GetAsync("/api/existencias?claveMedicamento=010000104200");
        Assert.Equal(HttpStatusCode.OK, stockResp.StatusCode);

        // 3. Enviar receta (FAR-3) -> 201 Created en primer intento, 200 OK si se repite
        var recetaBody = new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-2026-9901",
                    pacienteUuid = "11111111-1111-1111-1111-111111111111",
                    medicoPersonalUuid = "22222222-2222-2222-2222-222222222222",
                    cedulaMedico = "7654321",
                    cedulaTrabajoSocial = "TS-2026-00412",
                    nssCurp = (string?)null,
                    tipoReceta = "ORDINARIA",
                    entregasAutorizadas = (int?)null,
                    alergiasValidadasExpediente = true,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = new[]
                    {
                        new
                        {
                            claveMedicamento = "010000104200",
                            dosis = "850 mg",
                            viaAdministracion = "ORAL",
                            frecuenciaHoras = 12,
                            duracionDias = 15,
                            cantidadSolicitada = 30
                        }
                    }
                }
            }
        };

        var crearResp = await client.PostAsJsonAsync("/api/recetas", recetaBody);
        Assert.Equal(HttpStatusCode.Created, crearResp.StatusCode);

        var repetidaResp = await client.PostAsJsonAsync("/api/recetas", recetaBody);
        Assert.Equal(HttpStatusCode.OK, repetidaResp.StatusCode);

        using var crearJson = await JsonDocument.ParseAsync(await crearResp.Content.ReadAsStreamAsync());
        using var repetidaJson = await JsonDocument.ParseAsync(await repetidaResp.Content.ReadAsStreamAsync());
        var folio1 = crearJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString();
        var folio2 = repetidaJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString();
        Assert.Equal(folio1, folio2);

        // 4. Consultar estado con GET /api/recetas/{folioReceta} (FAR-4)
        var getResp = await client.GetAsync($"/api/recetas/{folio1}");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
    }

    [Fact]
    public async Task RecibirReceta_ConDatosInvalidos_Retorna400ConFormatoErrors()
    {
        await using var factory = CrearFactory($"Api400_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var tokenResp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "secreto",
            ["rol"] = "FAR_FARMACEUTICO"
        }));
        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var invalido = new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-INV-1",
                    pacienteUuid = "pac-1",
                    medicoPersonalUuid = "med-1",
                    cedulaMedico = "123",
                    tipoReceta = "ORDINARIA",
                    alergiasValidadasExpediente = false,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = Array.Empty<object>()
                }
            }
        };

        var resp = await client.PostAsJsonAsync("/api/recetas", invalido);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        using var json = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        Assert.True(json.RootElement.TryGetProperty("errors", out var errors));
        Assert.Equal("DATOS_INVALIDOS", errors[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task KitQuirurgico_ConFormatoDeQuirofano_SinIntervencionNiAnestesiologo_Retorna201()
    {
        await using var factory = CrearFactory($"ApiKitQx_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var tokenResp = await client.PostAsJsonAsync("/api/auth/token", new
        {
            clientId = "quirofano",
            clientSecret = "secret-qx",
            grantType = "client_credentials"
        });
        Assert.Equal(HttpStatusCode.OK, tokenResp.StatusCode);
        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // Cuerpo igual al que arma FarmaciaCliente de Quirófano: el anestesiólogo va en personalUuid.
        object Kit(string folio, string? personalUuid) => new
        {
            data = new
            {
                type = "despachoHospitalario",
                attributes = new
                {
                    moduloOrigen = "QX",
                    folioReferencia = folio,
                    pacienteUuid = "3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01",
                    personalUuid,
                    tipoDespacho = "KIT_QUIRURGICO",
                    camaOSala = "SALA-02",
                    prioridad = "NORMAL",
                    alergiasValidadasExpediente = true,
                    partidas = new[]
                    {
                        new
                        {
                            claveMedicamento = "010.000.0242.00",
                            dosis = "200 mg",
                            viaAdministracion = "INTRAVENOSA",
                            frecuenciaHoras = (int?)null,
                            cantidadSolicitada = 2
                        }
                    }
                }
            }
        };

        var creado = await client.PostAsJsonAsync("/api/despachos-hospitalarios",
            Kit("QX-MED-2026-000099", "c3d4e5f6-a7b8-4c9d-0e1f-2a3b4c5d6e7f"));
        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        using var creadoJson = await JsonDocument.ParseAsync(await creado.Content.ReadAsStreamAsync());
        var attrs = creadoJson.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("PREPARANDO", attrs.GetProperty("estado").GetString());
        Assert.Equal(1, attrs.GetProperty("observacionesClinicas").GetArrayLength());

        var sinAnestesiologo = await client.PostAsJsonAsync("/api/despachos-hospitalarios",
            Kit("QX-MED-2026-000100", null));
        Assert.Equal(HttpStatusCode.BadRequest, sinAnestesiologo.StatusCode);
        using var errorJson = await JsonDocument.ParseAsync(await sinAnestesiologo.Content.ReadAsStreamAsync());
        Assert.Equal("DATOS_INVALIDOS", errorJson.RootElement.GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task EndpointsBloque2_IntegracionQuirofanoCatalogoUrgenciasYDevoluciones_CumplenContrato()
    {
        await using var factory = CrearFactory($"ApiB2_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        // 1. Token via JSON (adaptabilidad para clientes externos además de x-www-form-urlencoded)
        var tokenResp = await client.PostAsJsonAsync("/api/auth/token", new
        {
            client_id = "quirofano",
            client_secret = "secreto-qx",
            rol = "SERVICIO"
        });
        Assert.Equal(HttpStatusCode.OK, tokenResp.StatusCode);

        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 2. FAR-1 Catálogo institucional filtrando por clave con puntos de Quirófano
        var medResp = await client.GetAsync("/api/medicamentos?claveMedicamento=010.000.0242.00");
        Assert.Equal(HttpStatusCode.OK, medResp.StatusCode);
        using var medJson = await JsonDocument.ParseAsync(await medResp.Content.ReadAsStreamAsync());
        Assert.Equal("medicamentos", medJson.RootElement.GetProperty("data").GetProperty("type").GetString());
        Assert.Equal(1, medJson.RootElement.GetProperty("data").GetProperty("attributes").GetArrayLength());

        // 3. FAR-6 Petición idéntica al documento INTEGRACION-FARMACIA.md de Quirófano (201 -> 200 repetida)
        var kitQxBody = new
        {
            data = new
            {
                type = "despachoHospitalario",
                attributes = new
                {
                    moduloOrigen = "QX",
                    folioReferencia = "QX-MED-2026-000012",
                    pacienteUuid = "3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01",
                    personalUuid = "c3d4e5f6-a7b8-4c9d-0e1f-2a3b4c5d6e7f",
                    tipoDespacho = "KIT_QUIRURGICO",
                    camaOSala = "SALA-02",
                    prioridad = "NORMAL",
                    alergiasValidadasExpediente = true,
                    tipoIntervencion = "Cirugía programada",
                    anestesiologoUuid = "22222222-2222-4222-8222-222222222222",
                    partidas = new[]
                    {
                        new
                        {
                            claveMedicamento = "010.000.0242.00",
                            dosis = "200 mg",
                            viaAdministracion = "INTRAVENOSA",
                            frecuenciaHoras = (int?)null,
                            cantidadSolicitada = 2
                        }
                    }
                }
            }
        };

        var qx1 = await client.PostAsJsonAsync("/api/despachos-hospitalarios", kitQxBody);
        Assert.Equal(HttpStatusCode.Created, qx1.StatusCode);
        using var qx1Json = await JsonDocument.ParseAsync(await qx1.Content.ReadAsStreamAsync());
        var qxAttrs = qx1Json.RootElement.GetProperty("data").GetProperty("attributes");
        var folioDespacho = qxAttrs.GetProperty("folioDespacho").GetString();
        Assert.Equal("PREPARANDO", qxAttrs.GetProperty("estado").GetString());
        Assert.Equal(0, qxAttrs.GetProperty("observacionesClinicas").GetArrayLength());

        var qx2 = await client.PostAsJsonAsync("/api/despachos-hospitalarios", kitQxBody);
        Assert.Equal(HttpStatusCode.OK, qx2.StatusCode);

        // FAR-7 Consultar despacho
        var qxGet = await client.GetAsync($"/api/despachos-hospitalarios/{folioDespacho}");
        Assert.Equal(HttpStatusCode.OK, qxGet.StatusCode);

        // 4. FAR-5 Solicitud Urgente
        var urgResp = await client.PostAsJsonAsync("/api/solicitudes-urgentes", new
        {
            data = new
            {
                type = "solicitudUrgente",
                attributes = new
                {
                    moduloOrigen = "URG",
                    folioReferencia = "URG-2026-777",
                    pacienteUuid = (string?)null,
                    personalUuid = "urg-user-1",
                    ubicacionDestino = "CARRO_ROJO_1",
                    prioridad = "URGENTE",
                    motivo = "Reposición urgente",
                    partidas = new[] { new { claveMedicamento = "010.000.0611.00", cantidadSolicitada = 2 } }
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, urgResp.StatusCode);

        // 5. FAR-8 Despacho Especializado Imagenología + FAR-9 Consulta
        var espResp = await client.PostAsJsonAsync("/api/despachos-especializados", new
        {
            data = new
            {
                type = "despachoEspecializado",
                attributes = new
                {
                    moduloOrigen = "IMG",
                    folioReferencia = "IMG-2026-000310",
                    pacienteUuid = "pac-img-9",
                    personalUuid = "rad-1",
                    tipoInsumo = "MEDIO_CONTRASTE",
                    prioridad = "URGENTE",
                    claveMedicamento = "010.000.4122.00",
                    cantidadSolicitada = 2,
                    funcionRenalValidada = true,
                    motivo = "Tomografía"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, espResp.StatusCode);
        using var espJson = await JsonDocument.ParseAsync(await espResp.Content.ReadAsStreamAsync());
        var folioEsp = espJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioDespacho").GetString();

        var espGet = await client.GetAsync($"/api/despachos-especializados/{folioEsp}");
        Assert.Equal(HttpStatusCode.OK, espGet.StatusCode);

        // 6. FAR-10 Devolución con cuerpo oficial
        var devResp = await client.PostAsJsonAsync("/api/devoluciones", new
        {
            data = new
            {
                type = "devolucionMedicacion",
                attributes = new
                {
                    moduloOrigen = "QX",
                    folioReferencia = "QX-DEV-001",
                    folioDespachoOrigen = folioDespacho,
                    pacienteUuid = "3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01",
                    personalUuid = "enf-qx-1",
                    motivo = "Sobrante íntegro",
                    partidas = new[]
                    {
                        new { claveMedicamento = "010.000.0242.00", numeroLote = "LOT-PRO-2026A", cantidadDevuelta = 1, empaqueIntegro = true }
                    }
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, devResp.StatusCode);
    }

    [Fact]
    public async Task EndpointsEntregaResurtiblesValesYDerechos_CumplenContratoHttp()
    {
        await using var factory = CrearFactory($"ApiEntResVal_{Guid.NewGuid():N}");
        var client = factory.CreateClient();

        var tokenResp = await client.PostAsJsonAsync("/api/auth/token", new
        {
            client_id = "farmacia",
            client_secret = "secreto-far",
            rol = "FAR_AUXILIAR"
        });
        using var tokenDoc = await JsonDocument.ParseAsync(await tokenResp.Content.ReadAsStreamAsync());
        var accessToken = tokenDoc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 1. Trabajo Social 72h provisional vs definitiva
        var derResp = await client.PostAsJsonAsync("/api/derechos/validar", new
        {
            data = new
            {
                type = "derechoPaciente",
                attributes = new
                {
                    pacienteUuid = "pac-http-1",
                    numeroCedulaTrabajoSocial = "TS-PROV-2026",
                    nssCurp = (string?)null
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, derResp.StatusCode);

        // 2. Crear receta resurtible (2 entregas) y consultar seguimiento + entrega 2 + entrega en ventanilla ordinaria
        var recOrd = await client.PostAsJsonAsync("/api/recetas", new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CONSULTA_EXTERNA",
                    folioReferencia = "CE-HTTP-ENT-1",
                    pacienteUuid = "pac-http-1",
                    medicoPersonalUuid = "med-http-1",
                    cedulaMedico = "998877",
                    tipoReceta = "ORDINARIA",
                    alergiasValidadasExpediente = true,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = new[]
                    {
                        new { claveMedicamento = "010.000.0104.00", dosis = "500 mg", viaAdministracion = "ORAL", cantidadSolicitada = 10 }
                    }
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, recOrd.StatusCode);
        using var recOrdJson = await JsonDocument.ParseAsync(await recOrd.Content.ReadAsStreamAsync());
        var folioOrd = recOrdJson.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioReceta").GetString();

        var entResp = await client.PostAsJsonAsync($"/api/recetas/{folioOrd}/entregar", new
        {
            pacienteUuidConfirmado = "pac-http-1",
            identidadConfirmada = true
        });
        Assert.Equal(HttpStatusCode.OK, entResp.StatusCode);

        // 3. Receta sin stock -> genera vale -> consultar GET /api/vales/{folioVale}
        var recVale = await client.PostAsJsonAsync("/api/recetas", new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-HTTP-VALE-1",
                    pacienteUuid = "pac-http-2",
                    medicoPersonalUuid = "med-http-2",
                    cedulaMedico = "112233",
                    tipoReceta = "RESURTIBLE",
                    entregasAutorizadas = 2,
                    alergiasValidadasExpediente = true,
                    fechaEmision = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    partidas = new[]
                    {
                        new { claveMedicamento = "010000415000", dosis = "20 UI", viaAdministracion = "SUBCUTANEA", cantidadSolicitada = 1 }
                    }
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, recVale.StatusCode);
        using var recValeJson = await JsonDocument.ParseAsync(await recVale.Content.ReadAsStreamAsync());
        var attrsVale = recValeJson.RootElement.GetProperty("data").GetProperty("attributes");
        var folioRecRes = attrsVale.GetProperty("folioReceta").GetString();
        var folioVale = attrsVale.GetProperty("foliosVales")[0].GetString();

        var getVale = await client.GetAsync($"/api/vales/{folioVale}");
        Assert.Equal(HttpStatusCode.OK, getVale.StatusCode);

        var getRes = await client.GetAsync($"/api/resurtibles/{folioRecRes}");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);

        var postRes = await client.PostAsync($"/api/resurtibles/{folioRecRes}/entregas", null);
        Assert.Equal(HttpStatusCode.Conflict, postRes.StatusCode);
    }
}
