using System.Net.Http.Headers;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Enums;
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

    public TrabajoSocialClient(
        HttpClient httpClient,
        IOptions<ModulosOptions> modulos,
        ITokenService tokenService,
        ILogger<TrabajoSocialClient> logger)
    {
        _httpClient = httpClient;
        _modulos = modulos.Value;
        _tokenService = tokenService;
        _logger = logger;
    }

    public async Task<ValidacionDerechoExternaResult> ValidarDerechosAsync(
        string? numeroCedula,
        string? nssCurp,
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
                PacienteUuid: null,
                ModuloDisponible: true,
                Observaciones: esVencida
                    ? "Estudio socioeconómico provisional (72h) vencido."
                    : "Validación ejecutada en modo Simulado (CONTRATO-HOSPITAL sección 7).",
                FechaVencimiento: fechaVencimientoSimulada);
        }

        try
        {
            var (token, _) = _tokenService.GenerarToken("farmacia", "FAR", RolesFarmacia.Servicio);
            var url = $"{_modulos.TrabajoSocial.UrlBase.TrimEnd('/')}/api/derechos-paciente" +
                      $"?numeroCedula={Uri.EscapeDataString(numeroCedula ?? string.Empty)}" +
                      $"&nssCurp={Uri.EscapeDataString(nssCurp ?? string.Empty)}";

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Trabajo Social respondió HTTP {StatusCode}", (int)resp.StatusCode);
                return new ValidacionDerechoExternaResult(false, "NO_DISPONIBLE", null, false,
                    $"Trabajo Social respondió HTTP {(int)resp.StatusCode}.");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");
            var vigente = attrs.TryGetProperty("vigente", out var vigProp) && vigProp.GetBoolean();
            var cobertura = attrs.TryGetProperty("tipoCobertura", out var cobProp)
                ? cobProp.GetString() ?? "DERECHOHABIENTE_IMSS"
                : "DERECHOHABIENTE_IMSS";
            var pacUuid = attrs.TryGetProperty("pacienteUuid", out var pacProp) ? pacProp.GetString() : null;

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

            return new ValidacionDerechoExternaResult(vigente, cobertura, pacUuid, true, obsVencimiento, fechaVencimiento);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Trabajo Social no disponible; aplicando contingencia de Sección 7.");
            return new ValidacionDerechoExternaResult(false, "NO_DISPONIBLE", null, false,
                "Módulo Trabajo Social no disponible (timeout o error de red).");
        }
    }
}
