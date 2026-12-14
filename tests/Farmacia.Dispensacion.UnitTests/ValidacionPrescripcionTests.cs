using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Features.Despachos;
using Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;
using Farmacia.Dispensacion.Application.Features.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class ValidacionPrescripcionTests
{
    private const string LlaveJwtPruebas = "test-unit-hospitalin-tai-clave-compartida-no-usar-en-produccion-64chars";
    private const string Paracetamol = "010000010400";
    private const string Metformina = "010000104200";
    private const string Morfina = "010000210200";
    private const string Insulina = "010000415000";

    private static async Task<ServiceProvider> CrearContenedorAsync(string dbName)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = dbName,
                ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                ["Modulos:Almacen:Modo"] = "Simulado"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config, dbName);

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await DatabaseSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<IWriteDbContext>());
        return provider;
    }

    private static ValidarPrescripcionCommand Validar(string? grupo, params PartidaPrescripcionItem[] partidas) =>
        new(null, null, grupo, null, partidas);

    [Fact]
    public async Task ValidarPrescripcion_Cdu11_DetectaDosisExcedidaViaIncorrectaAltoRiesgoYLasa()
    {
        await using var provider = await CrearContenedorAsync($"Presc_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        // Paracetamol 1500 mg cada 6 h: excede 1000 mg por toma y 4000 mg al día (6000 mg)
        var excedida = await sender.Send(Validar(null, new PartidaPrescripcionItem("010.000.0104.00", "1500 mg", "ORAL", 6)));
        Assert.Equal(ResultadoEvaluacionClinica.RequiereRevision, excedida.Resultado);
        Assert.False(excedida.DosisValidada);
        Assert.Equal(2, excedida.Alertas.Count(a => a.Tipo == TipoAlertaPrescripcion.DosisExcedida));
        Assert.Contains(excedida.ObservacionesClinicas, o => o.Contains("6000 mg por día", StringComparison.Ordinal));

        // 2 g se convierte a 2000 mg y excede por toma
        var gramos = await sender.Send(Validar(null, new PartidaPrescripcionItem(Paracetamol, "2 g", "VO", null)));
        Assert.Contains(gramos.Alertas, a => a.Tipo == TipoAlertaPrescripcion.DosisExcedida && a.Mensaje.Contains("2000 mg por toma"));

        // Dosis correcta: verificada contra las dos reglas
        var correcta = await sender.Send(Validar(null, new PartidaPrescripcionItem(Paracetamol, "500 mg", "oral", 8)));
        Assert.Equal(ResultadoEvaluacionClinica.Aprobada, correcta.Resultado);
        Assert.True(correcta.DosisValidada);
        Assert.True(correcta.ViaValidada);
        Assert.Empty(correcta.Alertas);

        // Vía que no corresponde a la presentación (tableta por vía intravenosa)
        var via = await sender.Send(Validar(null, new PartidaPrescripcionItem(Metformina, "850 mg", "IV", 12)));
        Assert.False(via.ViaValidada);
        var alertaVia = Assert.Single(via.Alertas, a => a.Tipo == TipoAlertaPrescripcion.ViaNoAutorizada);
        Assert.Equal(SeveridadAlertaPrescripcion.Critica, alertaVia.Severidad);
        Assert.Equal(ResultadoEvaluacionClinica.RequiereRevision, via.Resultado);

        // Morfina 10 mg IV: dosis correcta, pero alto riesgo y LASA con Hidromorfona
        var morfina = await sender.Send(Validar(null, new PartidaPrescripcionItem(Morfina, "10 mg", "INTRAVENOSA", null)));
        Assert.True(morfina.DosisValidada);
        Assert.True(morfina.AlertasLasaDetectadas);
        Assert.Contains(morfina.Alertas, a => a.Tipo == TipoAlertaPrescripcion.AltoRiesgo && a.Severidad == SeveridadAlertaPrescripcion.Critica);
        var lasa = Assert.Single(morfina.Alertas, a => a.Tipo == TipoAlertaPrescripcion.Lasa);
        Assert.Contains("Hidromorfona", lasa.MedicamentoSimilar);
        Assert.False(string.IsNullOrWhiteSpace(lasa.MedidaPrevencion));
        Assert.Equal(ResultadoEvaluacionClinica.Aprobada, morfina.Resultado); // LASA y alto riesgo alertan, no requieren revisión

        // Insulina sin regla de dosis: no verificable, sin alerta crítica de dosis
        var insulina = await sender.Send(Validar(null, new PartidaPrescripcionItem(Insulina, "20 UI", "SUBCUTANEA", 24)));
        Assert.False(insulina.DosisValidada);
        Assert.Contains(insulina.Alertas, a => a.Tipo == TipoAlertaPrescripcion.DosisNoVerificable && a.Severidad == SeveridadAlertaPrescripcion.Informativa);
        Assert.DoesNotContain(insulina.Alertas, a => a.Tipo == TipoAlertaPrescripcion.DosisExcedida);

        // Grupo pediátrico con tope menor
        var pediatrico = await sender.Send(Validar("pediatrico", new PartidaPrescripcionItem(Paracetamol, "750 mg", "ORAL", 8)));
        Assert.Equal(GrupoEtario.Pediatrico, pediatrico.GrupoEtario);
        Assert.Contains(pediatrico.Alertas, a => a.Tipo == TipoAlertaPrescripcion.DosisExcedida && a.Mensaje.Contains("PEDIATRICO"));

        await Assert.ThrowsAsync<ValidationException>(() => sender.Send(Validar("ANCIANO", new PartidaPrescripcionItem(Paracetamol, "500 mg", "ORAL", 8))));
        await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(Validar(null, new PartidaPrescripcionItem("999999999999", "1 mg", "ORAL", 8))));
    }

    [Fact]
    public async Task Far3YFar6_Cdu11_RegistranEvaluacionYAvisosDeDosisViaYLasa()
    {
        await using var provider = await CrearContenedorAsync($"PrescFlujo_{Guid.NewGuid():N}");
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var readDb = scope.ServiceProvider.GetRequiredService<IReadDbContext>();

        // Pacientes distintos para que el detector de duplicidades (24 h) no intervenga
        RecibirRecetaCommand Receta(string folioRef, string paciente, string dosis, int frecuencia) => new(
            "CE", folioRef, paciente, "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e", "7654321", "TS-PRESC-01", null,
            "ORDINARIA", null, true, DateTime.Now,
            [new PartidaRecetaItem(Paracetamol, dosis, "ORAL", frecuencia, 3, 10)]);

        // FAR-3 con dosis excedida: aviso en observaciones y evaluación que requiere revisión
        var excedida = await sender.Send(Receta("CE-PRESC-1", "pac-presc-1", "1500 mg", 6));
        Assert.Contains(excedida.ObservacionesClinicas, o => o.Contains("Dosis de Paracetamol excedida", StringComparison.Ordinal));
        var evalExcedida = await readDb.EvaluacionesClinicas
            .Join(readDb.Recetas, e => e.RecetaId, r => r.RecetaId, (e, r) => new { e, r.Folio })
            .Where(x => x.Folio == excedida.FolioReceta)
            .Select(x => x.e)
            .SingleAsync();
        Assert.Equal(ResultadoEvaluacionClinica.RequiereRevision, evalExcedida.Resultado);
        Assert.False(evalExcedida.DosisValidada);
        Assert.True(evalExcedida.ViaValidada);

        // FAR-3 con dosis correcta: evaluación aprobada con dosis y vía validadas
        var correcta = await sender.Send(Receta("CE-PRESC-2", "pac-presc-3", "500 mg", 8));
        Assert.DoesNotContain(correcta.ObservacionesClinicas, o => o.Contains("excedida", StringComparison.Ordinal));
        var evalCorrecta = await readDb.EvaluacionesClinicas
            .Join(readDb.Recetas, e => e.RecetaId, r => r.RecetaId, (e, r) => new { e, r.Folio })
            .Where(x => x.Folio == correcta.FolioReceta)
            .Select(x => x.e)
            .SingleAsync();
        Assert.Equal(ResultadoEvaluacionClinica.Aprobada, evalCorrecta.Resultado);
        Assert.True(evalCorrecta.DosisValidada);
        Assert.True(evalCorrecta.ViaValidada);
        Assert.False(evalCorrecta.AlertasLasaDetectadas);

        // FAR-6 SDU de Morfina 20 mg IV: dosis excedida y LASA en las observaciones
        var inicioSdu = DateTimeOffset.UtcNow;
        var sdu = await sender.Send(new CrearDespachoHospitalarioCommand(
            "HOS", "HOS-PRESC-1", "pac-presc-2", "c3d4e5f6-a7b8-4c9d-0e1f-2a3b4c5d6e7f", "UNIDOSIS_SDU", "CAMA-12",
            "NORMAL", true, [new PartidaDespachoHospitalarioItem(Morfina, "20 mg", "IV", 6, 2, OrdenUuid: "orden-sdu-1")],
            VentanaInicioUtc: inicioSdu, VentanaFinUtc: inicioSdu.AddHours(24),
            VersionOrdenes: "v1"));
        Assert.Contains(sdu.ObservacionesClinicas, o => o.Contains("Dosis de Morfina (Sulfato) excedida", StringComparison.Ordinal));
        Assert.Contains(sdu.ObservacionesClinicas, o => o.Contains("Alerta LASA", StringComparison.Ordinal));

        // La validación propia de CDU-11 puede registrar la evaluación de una receta existente
        var conFolio = await sender.Send(new ValidarPrescripcionCommand(
            null, correcta.FolioReceta, null, "farm-uuid-1", [new PartidaPrescripcionItem(Paracetamol, "500 mg", "ORAL", 8)]));
        Assert.Equal(correcta.FolioReceta, conFolio.FolioReceta);
        Assert.Equal(1, await readDb.EvaluacionesClinicas.CountAsync(e => e.EvaluadoPor == "farm-uuid-1"));

        var sinReceta = await Assert.ThrowsAsync<NotFoundException>(() => sender.Send(new ValidarPrescripcionCommand(
            null, "FAR-REC-NOEXISTE", null, null, [new PartidaPrescripcionItem(Paracetamol, "500 mg", "ORAL", 8)])));
        Assert.Equal("RECETA_NO_ENCONTRADA", sinReceta.Code);
    }

    [Fact]
    public async Task EndpointValidacionPrescripcion_Cdu11_RespetaRolesYFormatoContrato()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["UseInMemoryDatabase"] = "true",
                    ["InMemoryDatabaseName"] = $"ApiPresc_{Guid.NewGuid():N}",
                    ["Jwt:Llave"] = LlaveJwtPruebas,
                    ["Modulos:TrabajoSocial:Modo"] = "Simulado",
                    ["Modulos:Almacen:Modo"] = "Simulado",
                    ["Caducidades:EvaluacionAutomatica"] = "false",
                    ["Requerimientos:ConsolidacionAutomatica"] = "false"
                });
            });
        });

        var client = factory.CreateClient();
        var farmaceutico = await ObtenerTokenAsync(client, RolesFarmacia.Farmaceutico);
        var auxiliar = await ObtenerTokenAsync(client, RolesFarmacia.Auxiliar);

        object Cuerpo(string? grupo) => new
        {
            data = new
            {
                type = "validacionPrescripcion",
                attributes = new
                {
                    grupoEtario = grupo,
                    partidas = new[] { new { claveMedicamento = "010.000.2102.00", dosis = "10 mg", viaAdministracion = "IV", frecuenciaHoras = (int?)null } }
                }
            }
        };

        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(client, auxiliar, Cuerpo(null))).StatusCode);

        var ok = await EnviarAsync(client, farmaceutico, Cuerpo("ADULTO"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using (var json = await JsonDocument.ParseAsync(await ok.Content.ReadAsStreamAsync()))
        {
            var attrs = json.RootElement.GetProperty("data").GetProperty("attributes");
            Assert.Equal("validacionPrescripcion", json.RootElement.GetProperty("data").GetProperty("type").GetString());
            Assert.True(attrs.GetProperty("alertasLasaDetectadas").GetBoolean());
            Assert.Contains(attrs.GetProperty("alertas").EnumerateArray(),
                a => a.GetProperty("tipo").GetString() == "ALTO_RIESGO" && a.GetProperty("severidad").GetString() == "CRITICA");
            Assert.False(attrs.GetProperty("alertas")[0].TryGetProperty("medicamentoId", out _));
        }

        var invalido = await EnviarAsync(client, farmaceutico, Cuerpo("ANCIANO"));
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
    }

    private static async Task<string> ObtenerTokenAsync(HttpClient client, string rol)
    {
        var resp = await client.PostAsync("/api/auth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "farmacia",
            ["client_secret"] = "secreto-demo",
            ["rol"] = rol
        }));
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
        return doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("accessToken").GetString()!;
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient client, string token, object cuerpo)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/validacion-clinica/prescripcion");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = JsonContent.Create(cuerpo);
        return await client.SendAsync(req);
    }
}
