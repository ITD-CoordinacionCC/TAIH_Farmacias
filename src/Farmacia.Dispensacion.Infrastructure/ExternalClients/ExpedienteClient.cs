using System.Globalization;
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
/// Implementación híbrida (Simulado / Http) para Expediente Clínico conforme a la sección 7 de CONTRATO-HOSPITAL.md.
/// Usa el resumen clínico que publica Expediente (edad y peso; hoy no incluye laboratorios). La ruta es configurable en
/// Modulos:Expediente:RutaConsulta.
/// </summary>
public sealed class ExpedienteClient : IExpedienteClient
{
    private const string RutaPorDefecto = "/api/pacientes/{pacienteUuid}/resumen-clinico";

    private readonly HttpClient _httpClient;
    private readonly ModuloEndpointOptions _expediente;
    private readonly ITokenService _tokenService;
    private readonly ILogger<ExpedienteClient> _logger;
    private readonly ProveedorTokenSeguridad? _seguridad;

    public ExpedienteClient(
        HttpClient httpClient,
        IOptions<ModulosOptions> modulos,
        ITokenService tokenService,
        ILogger<ExpedienteClient> logger,
        ProveedorTokenSeguridad? seguridad = null)
    {
        _seguridad = seguridad;
        _httpClient = httpClient;
        _expediente = modulos.Value.Expediente;
        _tokenService = tokenService;
        _logger = logger;
    }

    public async Task<LaboratoriosPacienteResult> ObtenerLaboratoriosAsync(
        string pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(_expediente.Modo, "Simulado", StringComparison.OrdinalIgnoreCase))
        {
            // Valores de ejemplo de un adulto con función renal y hepática normales.
            return new LaboratoriosPacienteResult(true, true, true, 45, 70m, 95m, 0.9m, 25m, 22m, 0.8m, null,
                DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        var ruta = (string.IsNullOrWhiteSpace(_expediente.RutaConsulta) ? RutaPorDefecto : _expediente.RutaConsulta)
            .Replace("{pacienteUuid}", Uri.EscapeDataString(pacienteUuid.Trim()), StringComparison.Ordinal);
        var url = $"{_expediente.UrlBase.TrimEnd('/')}{ruta}";

        try
        {
            for (var intento = 1; ; intento++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                var delHospital = _seguridad is null ? null : await _seguridad.ObtenerAsync(intento > 1, cancellationToken);
                req.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer", delHospital ?? _tokenService.GenerarToken("farmacia", "FAR", RolesFarmacia.Servicio).AccessToken);

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                if (resp.StatusCode == HttpStatusCode.Unauthorized && intento == 1)
                {
                    continue;
                }

                if (resp.StatusCode == HttpStatusCode.NotFound)
                {
                    return SinDatos(moduloDisponible: true);
                }

                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Expediente respondió HTTP {StatusCode} al consultar laboratorios.", (int)resp.StatusCode);
                    return SinDatos(moduloDisponible: false);
                }

                await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                return Leer(doc.RootElement);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
                                   || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "Expediente no disponible; los laboratorios se muestran como no disponibles.");
            return SinDatos(moduloDisponible: false);
        }
    }

    private static LaboratoriosPacienteResult SinDatos(bool moduloDisponible) =>
        new(moduloDisponible, false, false, null, null, null, null, null, null, null, null, null);

    /// <summary>
    /// Lee la respuesta aceptando el envoltorio data.attributes y un objeto "laboratorios" anidado, con nombres alternativos.
    /// </summary>
    private static LaboratoriosPacienteResult Leer(JsonElement raiz)
    {
        var attrs = raiz.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                    && data.TryGetProperty("attributes", out var a)
            ? a
            : raiz;
        var labs = attrs.TryGetProperty("laboratorios", out var l) && l.ValueKind == JsonValueKind.Object ? l : attrs;

        decimal? Numero(params string[] nombres)
        {
            foreach (var fuente in new[] { labs, attrs })
            {
                foreach (var nombre in nombres)
                {
                    if (fuente.TryGetProperty(nombre, out var p))
                    {
                        if (p.ValueKind == JsonValueKind.Number) return p.GetDecimal();
                        if (p.ValueKind == JsonValueKind.String &&
                            decimal.TryParse(p.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return d;
                    }
                }
            }

            return null;
        }

        string? Texto(params string[] nombres)
        {
            foreach (var fuente in new[] { labs, attrs })
            {
                foreach (var nombre in nombres)
                {
                    if (fuente.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.String) return p.GetString();
                }
            }

            return null;
        }

        var edad = Numero("edadAnios", "edad");
        return new LaboratoriosPacienteResult(
            true,
            true,
            false,
            edad is { } e ? (int)e : null,
            Numero("pesoKg", "peso"),
            Numero("tfg", "tasaFiltracionGlomerular", "egfr"),
            Numero("creatininaSerica", "creatinina"),
            Numero("alt", "tgp"),
            Numero("ast", "tgo"),
            Numero("bilirrubinaTotal", "bilirrubina"),
            Texto("childPugh", "childPughClase"),
            Texto("fechaMuestra", "fecha"));
    }
}
