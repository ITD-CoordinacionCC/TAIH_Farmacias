using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.Infrastructure.ExternalClients;

/// <summary>
/// Implementación híbrida (Simulado / Http) para Almacén General conforme a la sección 7 de CONTRATO-HOSPITAL.md,
/// usando las rutas publicadas por Almacén: solicitudes-insumos, seguimiento, comprobantes y acuse de salidas.
/// </summary>
public sealed class AlmacenClient : IAlmacenClient
{
    private const string AreaFarmaciaPorDefecto = "00000000-0000-4000-8000-000000005109";

    private readonly HttpClient _httpClient;
    private readonly ModuloEndpointOptions _almacen;
    private readonly ITokenService _tokenService;
    private readonly ILogger<AlmacenClient> _logger;
    private readonly ProveedorTokenSeguridad? _seguridad;

    public AlmacenClient(
        HttpClient httpClient,
        IOptions<ModulosOptions> modulos,
        ITokenService tokenService,
        ILogger<AlmacenClient> logger,
        ProveedorTokenSeguridad? seguridad = null)
    {
        _seguridad = seguridad;
        _httpClient = httpClient;
        _almacen = modulos.Value.Almacen;
        _tokenService = tokenService;
        _logger = logger;
    }

    private bool EsSimulado => string.Equals(_almacen.Modo, "Simulado", StringComparison.OrdinalIgnoreCase);

    private string AreaId => Guid.TryParse(_almacen.AreaId, out var area) && area != Guid.Empty
        ? area.ToString()
        : AreaFarmaciaPorDefecto;

    public async Task<ResurtidoAlmacenResult> SolicitarResurtidoAsync(
        string claveMedicamento,
        int cantidadSolicitada,
        string folioReferencia,
        string prioridad,
        CancellationToken cancellationToken = default)
    {
        if (EsSimulado)
        {
            return new ResurtidoAlmacenResult(
                FolioRequisicion: $"ALM-REQ-SIM-{DateTime.Now:HHmmss}",
                Estado: "RECIBIDA",
                ModuloDisponible: true);
        }

        var payload = new
        {
            // Mismo borrador para el mismo folio y clave: Almacén responde 200 con el folio previo si se reintenta.
            borradorId = GenerarBorradorId(folioReferencia, claveMedicamento),
            areaSolicitanteId = Guid.Parse(AreaId),
            moduloOrigen = string.IsNullOrWhiteSpace(_almacen.ModuloOrigen) ? "FAR" : _almacen.ModuloOrigen.Trim(),
            prioridad = prioridad is PrioridadUrgente.Stat or "URGENTE" ? "URGENTE" : "NORMAL",
            partidas = new[] { new { clave = claveMedicamento, cantidad = (decimal)cantidadSolicitada } }
        };

        var respuesta = await EnviarAsync(HttpMethod.Post, "/api/solicitudes-insumos", payload, cancellationToken);
        using var cuerpo = respuesta.Cuerpo;

        if (respuesta.EsExito)
        {
            var folio = LeerCadena(Atributos(cuerpo), "folio");
            return new ResurtidoAlmacenResult(folio, "RECIBIDA", true);
        }

        if (respuesta.EsRechazo)
        {
            _logger.LogWarning("Almacén rechazó la solicitud de resurtido {Folio} con HTTP {Status}.", folioReferencia, (int)respuesta.Status!);
            return new ResurtidoAlmacenResult(null, "RECHAZADA", true);
        }

        return new ResurtidoAlmacenResult(null, "PENDIENTE", false);
    }

    public async Task<SeguimientoSolicitudAlmacenResult> ConsultarSeguimientoAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        if (EsSimulado)
        {
            return new SeguimientoSolicitudAlmacenResult(
                folioSolicitud, "SURTIDA", [$"ALM-SAL-SIM-{folioSolicitud}"], true, true);
        }

        var respuesta = await EnviarAsync(
            HttpMethod.Get, $"/api/solicitudes-insumos/{Uri.EscapeDataString(folioSolicitud)}/seguimiento", null, cancellationToken);
        using var cuerpo = respuesta.Cuerpo;

        if (!respuesta.EsExito)
        {
            return new SeguimientoSolicitudAlmacenResult(folioSolicitud, null, [], respuesta.EsRechazo, false);
        }

        var attrs = Atributos(cuerpo);
        var folios = new List<string>();
        if (attrs is { } a && a.TryGetProperty("comprobantes", out var comprobantes) && comprobantes.ValueKind == JsonValueKind.Array)
        {
            folios.AddRange(comprobantes.EnumerateArray()
                .Select(c => LeerCadena(c, "folio"))
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f!));
        }

        return new SeguimientoSolicitudAlmacenResult(
            LeerCadena(attrs, "folio") ?? folioSolicitud,
            LeerCadena(attrs, "estado"),
            folios,
            true,
            true);
    }

    public async Task<ComprobanteSalidaAlmacenResult> ObtenerComprobanteAsync(
        string folioSolicitud,
        string folioSalida,
        CancellationToken cancellationToken = default)
    {
        if (EsSimulado)
        {
            // Sin remisión simulada: la recepción técnica se basa solo en la verificación física.
            return new ComprobanteSalidaAlmacenResult(folioSolicitud, folioSalida, [], DisponibilidadRemision.NoDisponible);
        }

        var ruta = $"/api/solicitudes-insumos/{Uri.EscapeDataString(folioSolicitud)}/comprobantes/{Uri.EscapeDataString(folioSalida)}";
        var respuesta = await EnviarAsync(HttpMethod.Get, ruta, null, cancellationToken);
        using var cuerpo = respuesta.Cuerpo;

        if (!respuesta.EsExito)
        {
            return new ComprobanteSalidaAlmacenResult(
                folioSolicitud,
                folioSalida,
                [],
                respuesta.EsRechazo ? DisponibilidadRemision.NoEncontrado : DisponibilidadRemision.NoDisponible);
        }

        var attrs = Atributos(cuerpo);
        var partidas = new List<PartidaComprobanteAlmacen>();
        if (attrs is { } a && a.TryGetProperty("partidas", out var lista) && lista.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in lista.EnumerateArray())
            {
                var id = LeerCadena(p, "partidaSalidaId");
                var clave = LeerCadena(p, "clave");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(clave))
                {
                    continue;
                }

                partidas.Add(new PartidaComprobanteAlmacen(id, clave, LeerCadena(p, "lote"), LeerDecimal(p, "cantidad")));
            }
        }

        return new ComprobanteSalidaAlmacenResult(
            LeerCadena(attrs, "folioSolicitud") ?? folioSolicitud,
            LeerCadena(attrs, "folioSalida") ?? folioSalida,
            partidas,
            DisponibilidadRemision.Disponible);
    }

    public async Task<AcuseAlmacenResult> ConfirmarAcuseAsync(
        string folioSalida,
        IReadOnlyList<PartidaAcuseAlmacen> partidas,
        CancellationToken cancellationToken = default)
    {
        if (EsSimulado)
        {
            return new AcuseAlmacenResult(EstadoAcuseAlmacen.Enviado, true);
        }

        var payload = new
        {
            partidas = partidas.Select(p => new
            {
                partidaSalidaId = Guid.Parse(p.PartidaSalidaId),
                aceptada = p.Aceptada,
                rechazada = p.Rechazada,
                motivo = p.Motivo
            }).ToArray()
        };

        var respuesta = await EnviarAsync(
            HttpMethod.Post, $"/api/salidas/{Uri.EscapeDataString(folioSalida)}/acuse", payload, cancellationToken);
        respuesta.Cuerpo?.Dispose();

        if (respuesta.EsExito)
        {
            return new AcuseAlmacenResult(EstadoAcuseAlmacen.Enviado, true);
        }

        if (respuesta.EsRechazo)
        {
            _logger.LogWarning("Almacén rechazó el acuse de la salida {FolioSalida} con HTTP {Status}.", folioSalida, (int)respuesta.Status!);
            return new AcuseAlmacenResult(EstadoAcuseAlmacen.Rechazado, true);
        }

        return new AcuseAlmacenResult(EstadoAcuseAlmacen.Pendiente, false);
    }

    /// <summary>
    /// Envía la petición con token de servicio. Ante 401 genera un token nuevo y reintenta una vez (sección 7 del contrato).
    /// </summary>
    private async Task<RespuestaAlmacen> EnviarAsync(
        HttpMethod metodo,
        string ruta,
        object? cuerpo,
        CancellationToken cancellationToken)
    {
        var url = $"{_almacen.UrlBase.TrimEnd('/')}{ruta}";

        try
        {
            for (var intento = 1; ; intento++)
            {
                using var req = new HttpRequestMessage(metodo, url);
                if (cuerpo is not null)
                {
                    req.Content = JsonContent.Create(cuerpo);
                }

                var delHospital = _seguridad is null ? null : await _seguridad.ObtenerAsync(intento > 1, cancellationToken);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", delHospital ?? GenerarTokenServicio());

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                if (resp.StatusCode == HttpStatusCode.Unauthorized && intento == 1)
                {
                    continue;
                }

                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Almacén respondió HTTP {StatusCode} en {Ruta}.", (int)resp.StatusCode, ruta);
                    return new RespuestaAlmacen(resp.StatusCode, null);
                }

                if (resp.Content.Headers.ContentLength == 0)
                {
                    return new RespuestaAlmacen(resp.StatusCode, null);
                }

                await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
                var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                return new RespuestaAlmacen(resp.StatusCode, doc);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
                                   || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "Almacén no disponible en {Ruta}; la operación queda PENDIENTE.", ruta);
            return new RespuestaAlmacen(null, null);
        }
    }

    private string GenerarTokenServicio()
    {
        // Almacén identifica al solicitante con un UUID en sub, el área en area_id y valida el claim permiso.
        var sub = Guid.TryParse(_almacen.SolicitanteUuid, out var solicitante) && solicitante != Guid.Empty
            ? solicitante.ToString()
            : AreaId;
        var claims = new List<KeyValuePair<string, string>> { new("area_id", AreaId) };
        claims.AddRange(_almacen.Permisos
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => new KeyValuePair<string, string>("permiso", p.Trim())));

        var (token, _) = _tokenService.GenerarToken(sub, "FAR", RolesFarmacia.Servicio, null, claims);
        return token;
    }

    internal static Guid GenerarBorradorId(string folioReferencia, string clave)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes($"FAR:{folioReferencia.Trim()}:{clave.Trim()}"));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x30); // versión 3 (basado en nombre)
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // variante RFC 4122
        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>
    /// Almacén responde JSON plano para FAR; se acepta también el envoltorio data.attributes del contrato.
    /// </summary>
    private static JsonElement? Atributos(JsonDocument? doc)
    {
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var root = doc.RootElement;
        return root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
               data.TryGetProperty("attributes", out var attrs)
            ? attrs
            : root;
    }

    private static string? LeerCadena(JsonElement? elemento, string propiedad) =>
        elemento is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(propiedad, out var p)
            ? p.ValueKind switch
            {
                JsonValueKind.String => p.GetString(),
                JsonValueKind.Number => p.GetRawText(),
                _ => null
            }
            : null;

    private static decimal LeerDecimal(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var p)
            ? p.ValueKind switch
            {
                JsonValueKind.Number => p.GetDecimal(),
                JsonValueKind.String when decimal.TryParse(p.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => d,
                _ => 0m
            }
            : 0m;

    private sealed record RespuestaAlmacen(HttpStatusCode? Status, JsonDocument? Cuerpo)
    {
        public bool EsExito => Status is { } s && (int)s is >= 200 and < 300;

        /// <summary>4xx distinto de 401 y 429: Almacén rechazó los datos.</summary>
        public bool EsRechazo => Status is { } s && (int)s is >= 400 and < 500
                                 && s is not HttpStatusCode.Unauthorized and not HttpStatusCode.TooManyRequests;
    }
}
