using System.Text.Json;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.Infrastructure.Security;

/// <summary>
/// Token de servicio emitido por Seguridad Informática (OAuth 2.0 client credentials, POST /connect/token).
/// Se reutiliza hasta poco antes de vencer.
/// </summary>
public sealed class ProveedorTokenSeguridad
{
    public const string ClienteHttp = "seguridad";

    private static readonly TimeSpan MargenAntesDeVencer = TimeSpan.FromMinutes(1);

    private readonly IHttpClientFactory _clientes;
    private readonly ModuloEndpointOptions _seguridad;
    private readonly CuentaServicioOptions _cuenta;
    private readonly ILogger<ProveedorTokenSeguridad> _logger;
    private readonly SemaphoreSlim _turno = new(1, 1);

    private string? _token;
    private DateTimeOffset _vence;

    public ProveedorTokenSeguridad(
        IHttpClientFactory clientes,
        IOptions<ModulosOptions> modulos,
        IOptions<CuentaServicioOptions> cuenta,
        ILogger<ProveedorTokenSeguridad> logger)
    {
        _clientes = clientes;
        _seguridad = modulos.Value.Seguridad;
        _cuenta = cuenta.Value;
        _logger = logger;
    }

    private bool Activo =>
        string.Equals(_seguridad.Modo, "Http", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(_cuenta.ClientId)
        && !string.IsNullOrWhiteSpace(_cuenta.ClientSecret);

    /// <summary>
    /// Devuelve null si Seguridad no está activada, faltan las credenciales o no entregó el token; quien llama usa
    /// entonces el token firmado por Farmacia.
    /// </summary>
    public async Task<string?> ObtenerAsync(bool renovar = false, CancellationToken cancellationToken = default)
    {
        if (!Activo)
        {
            return null;
        }

        await _turno.WaitAsync(cancellationToken);
        try
        {
            if (!renovar && _token is not null && DateTimeOffset.UtcNow < _vence)
            {
                return _token;
            }

            _token = null;
            using var formulario = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _cuenta.ClientId,
                ["client_secret"] = _cuenta.ClientSecret
            });
            using var cliente = _clientes.CreateClient(ClienteHttp);
            using var resp = await cliente.PostAsync(
                $"{_seguridad.UrlBase.TrimEnd('/')}/connect/token", formulario, cancellationToken);

            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Seguridad respondió HTTP {StatusCode} al pedir el token de servicio.", (int)resp.StatusCode);
                return null;
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken));
            var raiz = doc.RootElement;
            var segundos = raiz.TryGetProperty("expires_in", out var vigencia) && vigencia.ValueKind == JsonValueKind.Number
                ? vigencia.GetInt32()
                : 0;

            _token = raiz.TryGetProperty("access_token", out var acceso) ? acceso.GetString() : null;
            _vence = DateTimeOffset.UtcNow.AddSeconds(segundos) - MargenAntesDeVencer;
            return _token;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
                                   || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "Seguridad no disponible al pedir el token de servicio.");
            return null;
        }
        finally
        {
            _turno.Release();
        }
    }
}
