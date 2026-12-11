using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Farmacia.Web.Tests.Infraestructura;

/// <summary>Petición que la interfaz web le hizo a la API falsa.</summary>
public sealed record PeticionRecibida(HttpMethod Metodo, string Ruta, string? Autorizacion, string? Cuerpo, string Consulta = "");

/// <summary>
/// Sustituye a Farmacia.Dispensacion.Api en las pruebas: responde según el método y la ruta, y guarda cada
/// petición para revisar qué mandó la Web. Lo que no está configurado responde una lista vacía.
/// </summary>
public sealed class ApiFalsa : HttpMessageHandler
{
    public const string TokenDePrueba = "token-de-prueba";

    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _respuestas = new();

    public ConcurrentQueue<PeticionRecibida> Peticiones { get; } = new();

    public ApiFalsa()
    {
        Responder(HttpMethod.Post, "/api/auth/token", HttpStatusCode.OK,
            "{\"data\":{\"type\":\"token\",\"attributes\":{\"accessToken\":\"" + TokenDePrueba + "\",\"tokenType\":\"Bearer\",\"expiresIn\":3600}}}");
    }

    public void Responder(HttpMethod metodo, string ruta, HttpStatusCode codigo, string json) =>
        _respuestas[Llave(metodo, ruta)] = () => new HttpResponseMessage(codigo)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    public void ResponderDatos(HttpMethod metodo, string ruta, string tipo, string atributosJson, HttpStatusCode codigo = HttpStatusCode.OK) =>
        Responder(metodo, ruta, codigo, "{\"data\":{\"type\":\"" + tipo + "\",\"attributes\":" + atributosJson + "}}");

    public void Fallar(HttpMethod metodo, string ruta) =>
        _respuestas[Llave(metodo, ruta)] = () => throw new HttpRequestException("Conexión rechazada");

    public IEnumerable<PeticionRecibida> A(HttpMethod metodo, string ruta) =>
        Peticiones.Where(p => p.Metodo == metodo && p.Ruta == ruta);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var ruta = request.RequestUri!.AbsolutePath;
        var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Peticiones.Enqueue(new PeticionRecibida(request.Method, ruta, request.Headers.Authorization?.ToString(), cuerpo,
            Uri.UnescapeDataString(request.RequestUri.Query)));

        return _respuestas.TryGetValue(Llave(request.Method, ruta), out var respuesta)
            ? respuesta()
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":{"type":"lista","attributes":[]}}""", Encoding.UTF8, "application/json")
            };
    }

    private static string Llave(HttpMethod metodo, string ruta) => $"{metodo.Method} {ruta}";
}
