using System.Collections.Concurrent;
using System.Text.Json;

namespace Farmacia.Dispensacion.Api.Swagger;

/// <summary>
/// Recuerda el último folio o id que regresó la API (solo en Development), para que Swagger y la web
/// de Farmacia propongan valores reales en los ejemplos sin tener que copiarlos a mano.
/// </summary>
public sealed class RegistroFoliosDemo
{
    private readonly ConcurrentDictionary<string, string> _valores = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Valores => _valores;

    public string? Obtener(string clave) => _valores.TryGetValue(clave, out var valor) ? valor : null;

    /// <summary>
    /// Busca el valor para un parámetro de ruta: primero el registrado para esa misma ruta base
    /// (por ejemplo, el folioDespacho de /api/despachos-especializados), luego el del mismo nombre en cualquier ruta.
    /// </summary>
    public string? ObtenerParaRuta(string rutaBase, string parametro)
    {
        var propio = Obtener($"{rutaBase}:{parametro}")
            ?? (Alias.TryGetValue($"{rutaBase}:{parametro}", out var alias) ? Obtener(alias) : null);
        if (propio is not null || EsNombreGenerico(parametro))
        {
            return propio;
        }

        return Obtener(parametro) ?? Obtener(Plural(parametro));
    }

    /// <summary>Folios que la API comparte entre rutas: la bitácora de envíos usa el folio del despacho.</summary>
    private static readonly Dictionary<string, string> Alias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/api/bitacora-envios:folio"] = "folioDespacho"
    };

    /// <summary>Lee la respuesta JSON del contrato y guarda los folios e ids que trae.</summary>
    public void Capturar(string ruta, ReadOnlySpan<byte> cuerpo)
    {
        try
        {
            using var documento = JsonDocument.Parse(cuerpo.ToArray());
            if (!documento.RootElement.TryGetProperty("data", out var data))
            {
                return;
            }

            var elemento = data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0 ? data[0] : data;
            if (elemento.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var atributos = elemento.TryGetProperty("attributes", out var attrs) ? attrs : elemento;
            if (atributos.ValueKind == JsonValueKind.Array)
            {
                // Las listas traen primero el registro más reciente.
                if (atributos.GetArrayLength() == 0)
                {
                    return;
                }

                atributos = atributos[0];
            }

            Recorrer(ruta.TrimEnd('/'), atributos, profundidad: 0);
        }
        catch (JsonException)
        {
            // Una respuesta que no es JSON del contrato no aporta folios.
        }
    }

    private void Recorrer(string ruta, JsonElement elemento, int profundidad)
    {
        if (profundidad > 3)
        {
            return;
        }

        if (elemento.ValueKind == JsonValueKind.Array)
        {
            if (elemento.GetArrayLength() > 0)
            {
                Recorrer(ruta, elemento[0], profundidad + 1);
            }

            return;
        }

        if (elemento.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var propiedad in elemento.EnumerateObject())
        {
            var nombre = propiedad.Name;
            var valor = propiedad.Value;
            if (EsClaveDeInteres(nombre))
            {
                var texto = valor.ValueKind switch
                {
                    JsonValueKind.String => valor.GetString(),
                    JsonValueKind.Number => valor.GetRawText(),
                    JsonValueKind.Array when valor.GetArrayLength() > 0 && valor[0].ValueKind == JsonValueKind.String => valor[0].GetString(),
                    _ => null
                };

                // Solo folios que generó Farmacia: así no se toma el folio de referencia que mandó otro módulo.
                var esFolioAjeno = nombre.StartsWith("folio", StringComparison.OrdinalIgnoreCase)
                    && texto?.StartsWith("FAR-", StringComparison.OrdinalIgnoreCase) != true;
                if (!string.IsNullOrWhiteSpace(texto) && !esFolioAjeno)
                {
                    _valores[nombre] = texto;
                    if (profundidad == 0)
                    {
                        _valores[$"{ruta}:{nombre}"] = texto;
                    }
                }
            }

            if (valor.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                Recorrer(ruta, valor, profundidad + 1);
            }
        }
    }

    private static bool EsClaveDeInteres(string nombre) =>
        nombre.StartsWith("folio", StringComparison.OrdinalIgnoreCase)
        || nombre.Equals("id", StringComparison.OrdinalIgnoreCase)
        || nombre.Equals("detalleId", StringComparison.OrdinalIgnoreCase)
        || nombre.Equals("claveInstitucional", StringComparison.OrdinalIgnoreCase);

    private static bool EsNombreGenerico(string parametro) =>
        parametro.Equals("id", StringComparison.OrdinalIgnoreCase) || parametro.Equals("folio", StringComparison.OrdinalIgnoreCase);

    /// <summary>folioVale → foliosVales, como lo regresa la receta.</summary>
    private static string Plural(string parametro) =>
        parametro.StartsWith("folio", StringComparison.OrdinalIgnoreCase) && parametro.Length > 5
            ? "folios" + parametro[5..] + "s"
            : parametro + "s";
}

/// <summary>Guarda los folios de las respuestas exitosas de /api para <see cref="RegistroFoliosDemo"/>.</summary>
public sealed class RegistroFoliosMiddleware
{
    private const int TamanoMaximo = 512 * 1024;
    private readonly RequestDelegate _siguiente;
    private readonly RegistroFoliosDemo _registro;

    public RegistroFoliosMiddleware(RequestDelegate siguiente, RegistroFoliosDemo registro)
    {
        _siguiente = siguiente;
        _registro = registro;
    }

    public async Task InvokeAsync(HttpContext contexto)
    {
        var ruta = contexto.Request.Path;
        if (!ruta.StartsWithSegments("/api") || ruta.StartsWithSegments("/api/auth") || ruta.StartsWithSegments("/api/demo"))
        {
            await _siguiente(contexto);
            return;
        }

        var original = contexto.Response.Body;
        await using var copia = new MemoryStream();
        contexto.Response.Body = copia;
        try
        {
            await _siguiente(contexto);
        }
        finally
        {
            contexto.Response.Body = original;
            copia.Position = 0;
            var esJson = contexto.Response.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;
            if (contexto.Response.StatusCode is >= 200 and < 300 && esJson && copia.Length is > 0 and <= TamanoMaximo)
            {
                _registro.Capturar(ruta.Value ?? string.Empty, copia.GetBuffer().AsSpan(0, (int)copia.Length));
            }

            copia.Position = 0;
            await copia.CopyToAsync(original, contexto.RequestAborted);
        }
    }
}
