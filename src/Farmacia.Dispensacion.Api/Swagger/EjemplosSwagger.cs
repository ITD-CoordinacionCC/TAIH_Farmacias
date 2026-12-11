using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Farmacia.Dispensacion.Api.Swagger;

/// <summary>
/// Ejemplos de <c>ejemplos-swagger.json</c> con sus marcadores ya resueltos: fecha y hora actuales,
/// una clave institucional nueva y el último folio que regresó la API.
/// </summary>
public sealed partial class EjemplosSwagger
{
    private const string Recurso = "Farmacia.Dispensacion.Api.Swagger.ejemplos-swagger.json";
    private static readonly JsonSerializerOptions SinEscapar = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Dictionary<string, string> _cuerpos;
    private readonly Dictionary<string, Dictionary<string, string>> _consultas;
    private readonly RegistroFoliosDemo _registro;
    private readonly TimeProvider _reloj;

    public EjemplosSwagger(RegistroFoliosDemo registro, TimeProvider reloj)
    {
        _registro = registro;
        _reloj = reloj;
        using var flujo = typeof(EjemplosSwagger).Assembly.GetManifestResourceStream(Recurso)
            ?? throw new InvalidOperationException($"No se encontró el recurso {Recurso}.");
        var raiz = JsonNode.Parse(flujo)!.AsObject();
        _cuerpos = raiz["cuerpos"]!.AsObject().ToDictionary(
            p => p.Key, p => p.Value!.ToJsonString(SinEscapar), StringComparer.OrdinalIgnoreCase);
        _consultas = raiz["consultas"]!.AsObject().ToDictionary(
            p => p.Key,
            p => p.Value!.AsObject().ToDictionary(q => q.Key, q => q.Value!.ToString(), StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Cuerpo de ejemplo para "METODO /api/ruta/{param}", o null si no hay.</summary>
    public JsonNode? Cuerpo(string operacion) =>
        _cuerpos.TryGetValue(operacion, out var plantilla) ? JsonNode.Parse(Resolver(plantilla)) : null;

    public IReadOnlyDictionary<string, string> Consultas(string operacion) =>
        _consultas.TryGetValue(operacion, out var valores) ? valores : new Dictionary<string, string>();

    private string Resolver(string plantilla)
    {
        // Un id que ocupa todo el valor ("{{ultimo:detalleId|1}}") se escribe como número, sin comillas.
        var texto = MarcadorCompleto().Replace(plantilla, m =>
        {
            var valor = Valor(m.Groups[1].Value);
            return EsId(m.Groups[1].Value) && long.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out _)
                ? valor
                : JsonSerializer.Serialize(valor);
        });
        return MarcadorEnTexto().Replace(texto, m => JsonEncodedText.Encode(Valor(m.Groups[1].Value)).ToString());
    }

    private string Valor(string marcador)
    {
        var ahora = _reloj.GetLocalNow();
        var hoy = DateOnly.FromDateTime(ahora.DateTime);
        if (marcador.StartsWith("ultimo:", StringComparison.OrdinalIgnoreCase))
        {
            var partes = marcador["ultimo:".Length..].Split('|', 2);
            return _registro.Obtener(partes[0]) ?? (partes.Length > 1 ? partes[1] : string.Empty);
        }

        return marcador switch
        {
            "hhmmss" => ahora.ToString("HHmmss", CultureInfo.InvariantCulture),
            "ahora" => ahora.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
            "hoy" => hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "claveNueva" => "0100" + ahora.ToString("HHmmss", CultureInfo.InvariantCulture) + "00",
            _ when DesplazamientoMeses().Match(marcador) is { Success: true } m =>
                hoy.AddMonths(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => marcador
        };
    }

    private static bool EsId(string marcador)
    {
        var nombre = marcador.Split('|', 2)[0];
        return nombre.StartsWith("ultimo:", StringComparison.OrdinalIgnoreCase)
            && (nombre.EndsWith("Id", StringComparison.Ordinal) || nombre.Equals("ultimo:id", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex("\"\\{\\{([^}]+)\\}\\}\"")]
    private static partial Regex MarcadorCompleto();

    [GeneratedRegex("\\{\\{([^}]+)\\}\\}")]
    private static partial Regex MarcadorEnTexto();

    [GeneratedRegex("^hoy([+-]\\d+)m$")]
    private static partial Regex DesplazamientoMeses();
}
