using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Farmacia.Dispensacion.Api.Swagger;

/// <summary>
/// Llena cada operación de Swagger con un ejemplo listo para "Try it out": el cuerpo, los filtros de consulta,
/// el último folio real en los parámetros de ruta y el rol que pide el endpoint.
/// </summary>
public sealed class EjemplosOperationFilter : IOperationFilter
{
    private readonly EjemplosSwagger _ejemplos;
    private readonly RegistroFoliosDemo _registro;

    public EjemplosOperationFilter(EjemplosSwagger ejemplos, RegistroFoliosDemo registro)
    {
        _ejemplos = ejemplos;
        _registro = registro;
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var ruta = "/" + (context.ApiDescription.RelativePath ?? string.Empty).Split('?')[0];
        var clave = $"{context.ApiDescription.HttpMethod?.ToUpperInvariant()} {ruta}";

        AgregarRoles(operation, context.MethodInfo);
        LlenarCuerpo(operation, clave);
        LlenarParametros(operation, clave, ruta);
    }

    private void LlenarCuerpo(OpenApiOperation operation, string clave)
    {
        var ejemplo = _ejemplos.Cuerpo(clave);
        if (ejemplo is null)
        {
            return;
        }

        if (operation.RequestBody?.Content is not { Count: > 0 } contenido)
        {
            // Endpoints que leen el cuerpo a mano: Swagger no conoce su forma, así que se agrega aquí.
            var media = new OpenApiMediaType { Schema = new OpenApiSchema { Type = JsonSchemaType.Object } };
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType> { ["application/json"] = media }
            };
            AsignarEjemplo(media, ejemplo);
            return;
        }

        foreach (var media in contenido.Values.OfType<OpenApiMediaType>())
        {
            AsignarEjemplo(media, ejemplo.DeepClone());
        }
    }

    /// <summary>Un ejemplo suelto, o varios con nombre ({"ejemplos": {...}}) que Swagger muestra en una lista.</summary>
    private static void AsignarEjemplo(OpenApiMediaType media, JsonNode ejemplo)
    {
        if (ejemplo is JsonObject objeto && objeto["ejemplos"] is JsonObject conNombre)
        {
            media.Examples = conNombre.ToDictionary(
                e => e.Key,
                e => (IOpenApiExample)new OpenApiExample { Summary = e.Key, Value = e.Value!.DeepClone() });
            return;
        }

        media.Example = ejemplo;
    }

    private void LlenarParametros(OpenApiOperation operation, string clave, string ruta)
    {
        if (operation.Parameters is null)
        {
            return;
        }

        var consultas = _ejemplos.Consultas(clave);
        foreach (var parametro in operation.Parameters.OfType<OpenApiParameter>())
        {
            var nombre = parametro.Name ?? string.Empty;
            string? valor = parametro.In switch
            {
                ParameterLocation.Query => consultas.TryGetValue(nombre, out var consulta) ? consulta : null,
                ParameterLocation.Path => _registro.ObtenerParaRuta(RutaBase(ruta, nombre), nombre),
                _ => null
            };

            if (valor is not null)
            {
                parametro.Example = long.TryParse(valor, out var numero) && parametro.In == ParameterLocation.Path && nombre == "id"
                    ? JsonValue.Create(numero)
                    : JsonValue.Create(valor);
            }
        }
    }

    /// <summary>"/api/despachos-hospitalarios/{folioDespacho}/despachar" → "/api/despachos-hospitalarios".</summary>
    private static string RutaBase(string ruta, string parametro)
    {
        var indice = ruta.IndexOf("{" + parametro + "}", StringComparison.OrdinalIgnoreCase);
        return indice > 0 ? ruta[..indice].TrimEnd('/') : ruta;
    }

    private static void AgregarRoles(OpenApiOperation operation, MethodInfo metodo)
    {
        if (metodo.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
        {
            operation.Description = Unir(operation.Description, "**Sin token.**");
            return;
        }

        var roles = metodo.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Roles).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r))
            ?? metodo.DeclaringType?.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Select(a => a.Roles).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r));
        if (!string.IsNullOrWhiteSpace(roles))
        {
            var lista = string.Join(", ", roles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(r => $"`{r}`"));
            operation.Description = Unir(operation.Description, $"**Rol del token:** {lista}");
        }
    }

    private static string Unir(string? descripcion, string texto) =>
        string.IsNullOrWhiteSpace(descripcion) ? texto : $"{descripcion}\n\n{texto}";
}
