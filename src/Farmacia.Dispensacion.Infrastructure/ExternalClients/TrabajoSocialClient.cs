using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.Infrastructure.ExternalClients;

/// <summary>
/// Implementación híbrida (Simulado / Http) para Trabajo Social conforme a Sección 7 de CONTRATO-HOSPITAL.md.
/// </summary>
public sealed class TrabajoSocialClient : ITrabajoSocialClient
{
    private readonly HttpClient _httpClient;
    private readonly ModulosOptions _modulos;
    private readonly ITokenService _tokenService;
    private readonly ILogger<TrabajoSocialClient> _logger;
    private readonly ProveedorTokenSeguridad? _seguridad;

    public TrabajoSocialClient(
        HttpClient httpClient,
        IOptions<ModulosOptions> modulos,
        ITokenService tokenService,
        ILogger<TrabajoSocialClient> logger,
        ProveedorTokenSeguridad? seguridad = null)
    {
        _httpClient = httpClient;
        _modulos = modulos.Value;
        _tokenService = tokenService;
        _logger = logger;
        _seguridad = seguridad;
    }

    public async Task<ValidacionDerechoExternaResult> ValidarDerechosAsync(
        string? numeroCedula,
        string? nssCurp,
        string? pacienteUuid = null,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(_modulos.TrabajoSocial.Modo, "Simulado", StringComparison.OrdinalIgnoreCase))
        {
            var esInvalida = string.Equals(numeroCedula, "INVALIDA", StringComparison.OrdinalIgnoreCase);
            var esVencida = numeroCedula?.Contains("VENCID", StringComparison.OrdinalIgnoreCase) == true;
            var esProvisional = numeroCedula?.Contains("PROV", StringComparison.OrdinalIgnoreCase) == true;

            DateTime? fechaVencimientoSimulada = esVencida
                ? DateTime.Now.AddHours(-1)
                : esProvisional
                    ? DateTime.Now.AddHours(72)
                    : null;

            var vigenteSimulada = !esInvalida && !esVencida;
            var tipoCobertura = esInvalida
                ? "SIN_COBERTURA"
                : fechaVencimientoSimulada.HasValue
                    ? "ESTUDIO_SOCIOECONOMICO_PROVISIONAL_72H"
                    : "DERECHOHABIENTE_IMSS";

            return new ValidacionDerechoExternaResult(
                Vigente: vigenteSimulada,
                TipoCobertura: tipoCobertura,
                PacienteUuid: pacienteUuid,
                ModuloDisponible: true,
                Observaciones: esVencida
                    ? "Estudio socioeconómico provisional (72h) vencido."
                    : "Validación ejecutada en modo Simulado (CONTRATO-HOSPITAL sección 7).",
                FechaVencimiento: fechaVencimientoSimulada);
        }

        try
        {
            var url = ConstruirUrlConsulta(numeroCedula, nssCurp, pacienteUuid);
            using var resp = await EnviarConTokenAsync(url, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Trabajo Social respondió HTTP {StatusCode}", (int)resp.StatusCode);
                return new ValidacionDerechoExternaResult(false, "NO_DISPONIBLE", null, false,
                    $"Trabajo Social respondió HTTP {(int)resp.StatusCode}.");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var attrs = doc.RootElement.TryGetProperty("data", out var dataProp) &&
                        dataProp.TryGetProperty("attributes", out var attrsProp)
                ? attrsProp
                : doc.RootElement;

            var vigente = EvaluarVigencia(attrs);
            var cobertura = LeerString(attrs, "institucion", "tipoCobertura") ?? "DERECHOHABIENTE_IMSS";
            var pacUuid = LeerString(attrs, "pacienteId", "pacienteUuid");
            var estudioId = LeerString(attrs, "estudioSocioeconomicoId");
            var numAfiliacion = LeerString(attrs, "numeroAfiliacion");

            DateTime? fechaVencimiento = null;
            string? obsVencimiento = null;
            if (attrs.TryGetProperty("fechaVencimiento", out var vencProp) && vencProp.ValueKind == JsonValueKind.String)
            {
                var raw = vencProp.GetString();
                if (!string.IsNullOrWhiteSpace(raw) && DateTime.TryParse(raw, out var parsed))
                {
                    fechaVencimiento = parsed;
                    var esSoloFecha = raw.Trim().Length == 10;
                    var limite = esSoloFecha ? parsed.Date.AddDays(1).AddTicks(-1) : parsed;
                    if (limite < DateTime.Now)
                    {
                        vigente = false;
                        obsVencimiento = $"Estudio socioeconómico provisional vencido ({raw}).";
                    }
                }
            }

            var obsFinal = obsVencimiento
                ?? (estudioId is not null || numAfiliacion is not null
                    ? $"TS Estudio:{estudioId ?? "N/A"} Afiliación:{numAfiliacion ?? "N/A"}"
                    : null);

            return new ValidacionDerechoExternaResult(vigente, cobertura, pacUuid, true, obsFinal, fechaVencimiento);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Trabajo Social no disponible; aplicando contingencia de Sección 7.");
            return new ValidacionDerechoExternaResult(false, "NO_DISPONIBLE", null, false,
                "Módulo Trabajo Social no disponible (timeout o error de red).");
        }
    }

    public async Task<PersonalSaludResult> ObtenerPersonalPorUuidAsync(
        string personalUuid,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(_modulos.TrabajoSocial.Modo, "Simulado", StringComparison.OrdinalIgnoreCase))
        {
            return new PersonalSaludResult(
                PersonalUuid: personalUuid,
                CedulaProfesional: "SIM-7654321",
                NombreCompleto: "Médico Simulado",
                ModuloDisponible: true,
                Simulado: true);
        }

        try
        {
            var url = $"{_modulos.TrabajoSocial.UrlBase.TrimEnd('/')}/api/personal/{Uri.EscapeDataString(personalUuid)}";
            using var resp = await EnviarConTokenAsync(url, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Trabajo Social /api/personal respondió HTTP {StatusCode}", (int)resp.StatusCode);
                return new PersonalSaludResult(personalUuid, null, null, false);
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var attrs = doc.RootElement.TryGetProperty("data", out var dataProp) &&
                        dataProp.TryGetProperty("attributes", out var attrsProp)
                ? attrsProp
                : doc.RootElement;

            var cedula = LeerString(attrs, "cedulaProfesional", "cedula");
            var nombre = LeerString(attrs, "nombreCompleto", "nombre");
            return new PersonalSaludResult(personalUuid, cedula, nombre, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "No fue posible consultar personal {PersonalUuid} en Trabajo Social.", personalUuid);
            return new PersonalSaludResult(personalUuid, null, null, false);
        }
    }

    private async Task<HttpResponseMessage> EnviarConTokenAsync(string url, CancellationToken cancellationToken)
    {
        for (var intento = 1; ; intento++)
        {
            var tokenSeguridad = _seguridad is null
                ? null
                : await _seguridad.ObtenerAsync(intento > 1, cancellationToken);
            var token = tokenSeguridad
                ?? _tokenService.GenerarToken("farmacia", "FAR", RolesFarmacia.Servicio).AccessToken;

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (resp.StatusCode == HttpStatusCode.Unauthorized && intento == 1 && _seguridad is not null)
            {
                resp.Dispose();
                continue;
            }

            return resp;
        }
    }

    private string ConstruirUrlConsulta(string? numeroCedula, string? nssCurp, string? pacienteUuid)
    {
        var baseUrl = _modulos.TrabajoSocial.UrlBase.TrimEnd('/');
        var pacEsc = Uri.EscapeDataString(pacienteUuid ?? string.Empty);
        var cedulaEsc = Uri.EscapeDataString(numeroCedula ?? string.Empty);
        var nssEsc = Uri.EscapeDataString(nssCurp ?? string.Empty);
        var idEfectivo = !string.IsNullOrWhiteSpace(pacienteUuid)
            ? pacEsc
            : !string.IsNullOrWhiteSpace(numeroCedula) ? cedulaEsc : nssEsc;

        if (!string.IsNullOrWhiteSpace(_modulos.TrabajoSocial.RutaConsulta))
        {
            var ruta = _modulos.TrabajoSocial.RutaConsulta.TrimStart('/')
                .Replace("{pacienteId}", idEfectivo, StringComparison.OrdinalIgnoreCase)
                .Replace("{pacienteUuid}", idEfectivo, StringComparison.OrdinalIgnoreCase)
                .Replace("{numeroCedula}", cedulaEsc, StringComparison.OrdinalIgnoreCase)
                .Replace("{nssCurp}", nssEsc, StringComparison.OrdinalIgnoreCase)
                .Replace("{id}", idEfectivo, StringComparison.OrdinalIgnoreCase);
            return $"{baseUrl}/{ruta}";
        }

        // Ruta oficial confirmada por Trabajo Social (puerto 5080): GET /api/trabajo-social/pacientes/{pacienteId}/derechohabiencia
        return $"{baseUrl}/api/trabajo-social/pacientes/{idEfectivo}/derechohabiencia";
    }

    private static bool EvaluarVigencia(JsonElement attrs)
    {
        if (attrs.TryGetProperty("vigente", out var vigProp) &&
            vigProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return vigProp.GetBoolean();
        }

        var estado = LeerString(attrs, "estado");
        if (string.IsNullOrWhiteSpace(estado))
        {
            return false;
        }

        return estado.Trim().ToUpperInvariant() is "VIGENTE" or "ACTIVO" or "ACTIVA" or "AUTORIZADO";
    }

    private static string? LeerString(JsonElement obj, params string[] nombres)
    {
        foreach (var nombre in nombres)
        {
            if (obj.TryGetProperty(nombre, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var val = prop.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    return val;
                }
            }
        }

        return null;
    }
}
