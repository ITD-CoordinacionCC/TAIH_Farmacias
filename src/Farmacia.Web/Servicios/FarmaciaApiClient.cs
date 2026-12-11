using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Farmacia.Web.Seguridad;
using Microsoft.AspNetCore.WebUtilities;

namespace Farmacia.Web.Servicios;

/// <summary>Resultado de una llamada a la API: los datos, o los mensajes de error listos para mostrar.</summary>
public sealed class ResultadoApi<T>
{
    public bool Exito { get; private init; }
    public T? Datos { get; private init; }
    public HttpStatusCode Codigo { get; private init; }
    public IReadOnlyList<string> Errores { get; private init; } = [];

    public static ResultadoApi<T> Correcto(T? datos, HttpStatusCode codigo) => new() { Exito = true, Datos = datos, Codigo = codigo };

    public static ResultadoApi<T> Fallido(HttpStatusCode codigo, IReadOnlyList<string> errores) => new() { Codigo = codigo, Errores = errores };
}

/// <summary>La API respondió 401: el token venció y hay que volver a iniciar sesión.</summary>
public sealed class SesionExpiradaException() : Exception("La sesión expiró.");

/// <summary>
/// Cliente de <c>Farmacia.Dispensacion.Api</c>. Envuelve los cuerpos en <c>{ data: { type, attributes } }</c>,
/// desenvuelve las respuestas y convierte la lista <c>errors</c> del contrato en mensajes para el usuario.
/// </summary>
public sealed class FarmaciaApiClient(HttpClient http, ILogger<FarmaciaApiClient> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public const string MensajeSinConexion = "No se pudo conectar con la API de Farmacia. Intenta de nuevo en unos minutos.";

    public Task<ResultadoApi<T>> GetAsync<T>(string ruta, CancellationToken cancelacion = default) =>
        EnviarAsync<T>(HttpMethod.Get, ruta, null, null, cancelacion);

    public Task<ResultadoApi<T>> PostAsync<T>(string ruta, string tipo, object atributos, CancellationToken cancelacion = default) =>
        EnviarAsync<T>(HttpMethod.Post, ruta, tipo, atributos, cancelacion);

    public Task<ResultadoApi<T>> PutAsync<T>(string ruta, string tipo, object atributos, CancellationToken cancelacion = default) =>
        EnviarAsync<T>(HttpMethod.Put, ruta, tipo, atributos, cancelacion);

    /// <summary>Arma una ruta con su query string, omitiendo los filtros vacíos.</summary>
    public static string Ruta(string ruta, params (string Nombre, string? Valor)[] filtros)
    {
        var presentes = filtros
            .Where(f => !string.IsNullOrWhiteSpace(f.Valor))
            .Select(f => new KeyValuePair<string, string?>(f.Nombre, f.Valor!.Trim()));
        return QueryHelpers.AddQueryString(ruta, presentes);
    }

    /// <summary>Escapa un folio u otro valor que va dentro de la ruta.</summary>
    public static string Segmento(string valor) => Uri.EscapeDataString(valor.Trim());

    private async Task<ResultadoApi<T>> EnviarAsync<T>(HttpMethod metodo, string ruta, string? tipo, object? atributos, CancellationToken cancelacion)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta.TrimStart('/'));
        if (tipo is not null)
        {
            solicitud.Content = JsonContent.Create(new { data = new { type = tipo, attributes = atributos } }, options: Json);
        }

        HttpResponseMessage respuesta;
        try
        {
            respuesta = await http.SendAsync(solicitud, cancelacion);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancelacion.IsCancellationRequested))
        {
            logger.LogError(ex, "Sin respuesta de la API en {Metodo} {Ruta}", metodo, ruta);
            return ResultadoApi<T>.Fallido(HttpStatusCode.ServiceUnavailable, [MensajeSinConexion]);
        }

        using (respuesta)
        {
            if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new SesionExpiradaException();
            }

            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (respuesta.IsSuccessStatusCode)
            {
                return ResultadoApi<T>.Correcto(LeerAtributos<T>(cuerpo), respuesta.StatusCode);
            }

            logger.LogWarning("La API respondió {Codigo} en {Metodo} {Ruta}", (int)respuesta.StatusCode, metodo, ruta);
            return ResultadoApi<T>.Fallido(respuesta.StatusCode, LeerErrores(cuerpo, respuesta.StatusCode));
        }
    }

    private static T? LeerAtributos<T>(string cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return default;
        }

        using var documento = JsonDocument.Parse(cuerpo);
        return documento.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("attributes", out var atributos)
            ? atributos.Deserialize<T>(Json)
            : default;
    }

    /// <summary>
    /// Lee los mensajes de error. Acepta el formato del contrato (<c>errors: [{ detail }]</c>) y el de validación
    /// de ASP.NET (<c>errors: { campo: [mensajes] }</c>).
    /// </summary>
    internal static IReadOnlyList<string> LeerErrores(string cuerpo, HttpStatusCode codigo)
    {
        var mensajes = new List<string>();
        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            if (documento.RootElement.TryGetProperty("errors", out var errores))
            {
                if (errores.ValueKind == JsonValueKind.Array)
                {
                    foreach (var error in errores.EnumerateArray())
                    {
                        if (error.TryGetProperty("detail", out var detalle) && detalle.GetString() is { Length: > 0 } texto)
                        {
                            mensajes.Add(texto);
                        }
                    }
                }
                else if (errores.ValueKind == JsonValueKind.Object)
                {
                    foreach (var campo in errores.EnumerateObject())
                    {
                        mensajes.AddRange(campo.Value.EnumerateArray().Select(m => m.GetString()).OfType<string>());
                    }
                }
            }
        }
        catch (JsonException)
        {
            // El cuerpo no es JSON; se usa el mensaje genérico.
        }

        if (mensajes.Count == 0)
        {
            mensajes.Add(codigo switch
            {
                HttpStatusCode.Forbidden => "Tu rol no tiene permiso para esta operación.",
                HttpStatusCode.NotFound => "No se encontró el registro.",
                _ => $"La API de Farmacia respondió con un error ({(int)codigo})."
            });
        }

        return mensajes;
    }
}

/// <summary>Agrega a cada llamada el token del usuario que tiene la sesión abierta.</summary>
public sealed class TokenSesionHandler(IHttpContextAccessor contexto) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = contexto.HttpContext?.User.FindFirst(ClaimsFarmacia.TokenApi)?.Value;
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
