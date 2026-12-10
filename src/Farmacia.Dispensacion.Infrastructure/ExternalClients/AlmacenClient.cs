using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.Infrastructure.ExternalClients;

/// <summary>
/// Implementación híbrida (Simulado / Http) para Almacén General conforme a Sección 7 de CONTRATO-HOSPITAL.md.
/// </summary>
public sealed class AlmacenClient : IAlmacenClient
{
    private readonly HttpClient _httpClient;
    private readonly ModulosOptions _modulos;
    private readonly ITokenService _tokenService;
    private readonly ILogger<AlmacenClient> _logger;

    public AlmacenClient(
        HttpClient httpClient,
        IOptions<ModulosOptions> modulos,
        ITokenService tokenService,
        ILogger<AlmacenClient> logger)
    {
        _httpClient = httpClient;
        _modulos = modulos.Value;
        _tokenService = tokenService;
        _logger = logger;
    }

    public async Task<ResurtidoAlmacenResult> SolicitarResurtidoAsync(
        string claveMedicamento,
        int cantidadSolicitada,
        string folioReferencia,
        string prioridad,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(_modulos.Almacen.Modo, "Simulado", StringComparison.OrdinalIgnoreCase))
        {
            return new ResurtidoAlmacenResult(
                FolioRequisicion: $"ALM-REQ-SIM-{DateTime.Now:HHmmss}",
                Estado: "RECIBIDA",
                ModuloDisponible: true);
        }

        try
        {
            var (token, _) = _tokenService.GenerarToken("farmacia", "FAR", RolesFarmacia.Servicio);
            var url = $"{_modulos.Almacen.UrlBase.TrimEnd('/')}/api/requisiciones-medicamentos";

            var payload = ContratoHelper.Envolver("requisicionMedicamento", new
            {
                moduloOrigen = "FAR",
                folioReferencia,
                prioridad = prioridad == PrioridadUrgente.Stat ? "URGENTE" : "NORMAL",
                motivo = "Desabasto detectado en alistamiento de receta",
                partidas = new[] { new { claveMedicamento, cantidadSolicitada } }
            });

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(payload)
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Almacén respondió HTTP {StatusCode}", (int)resp.StatusCode);
                return new ResurtidoAlmacenResult(null, "PENDIENTE", false);
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");

            var folio = attrs.TryGetProperty("folioRequisicion", out var fProp) ? fProp.GetString() : null;
            var estado = attrs.TryGetProperty("estado", out var eProp) ? eProp.GetString() ?? "RECIBIDA" : "RECIBIDA";
            return new ResurtidoAlmacenResult(folio, estado, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Almacén no disponible; la solicitud queda en estado PENDIENTE.");
            return new ResurtidoAlmacenResult(null, "PENDIENTE", false);
        }
    }
}
