namespace Farmacia.Dispensacion.Api.Middleware;

/// <summary>Limita la instancia intermodular al contrato consumido por los otros módulos.</summary>
public sealed class SuperficieApiMiddleware(RequestDelegate next, IConfiguration configuration)
{
    private static readonly (string Method, string Pattern)[] RutasPublicas =
    [
        ("POST", "^/api/auth/token$"),
        ("GET", "^/api/medicamentos$"),
        ("GET", "^/api/existencias$"),
        ("POST", "^/api/recetas$"),
        ("GET", "^/api/recetas/[^/]+$"),
        ("POST", "^/api/derechos/validar$"),
        ("POST", "^/api/solicitudes-urgentes$"),
        ("POST", "^/api/despachos-hospitalarios$"),
        ("GET", "^/api/despachos-hospitalarios/[^/]+$"),
        // Piso cancela el snapshot vigente y el anestesiólogo de Quirófano concilia el kit (caso de uso 08).
        ("POST", "^/api/despachos-hospitalarios/[^/]+/cancelar-snapshot$"),
        ("POST", "^/api/despachos-hospitalarios/[^/]+/conciliar-consumo$"),
        // El módulo receptor acusa lo que Farmacia le envió (caso de uso 22).
        ("POST", "^/api/bitacora-envios/[^/]+/acuse$"),
        // El médico prescriptor autoriza la alternativa terapéutica (caso de uso 25).
        ("POST", "^/api/alternativas-terapeuticas/propuestas/[^/]+/autorizar$"),
        // Los módulos consumidores sondean los cambios del catálogo (caso de uso 28).
        ("GET", "^/api/medicamentos/cambios$"),
        ("POST", "^/api/despachos-especializados$"),
        ("GET", "^/api/despachos-especializados/[^/]+$"),
        ("POST", "^/api/devoluciones$"),
        ("POST", "^/api/reacciones-adversas$"),
        ("GET", "^/api/reacciones-adversas/[^/]+$"),
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        if (string.Equals(configuration["Api:Superficie"], "Intermodular", StringComparison.OrdinalIgnoreCase)
            && !context.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase)
            && !EsRutaPublica(context.Request.Method, context.Request.Path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
    }

    public static bool EsRutaPublica(string method, string path)
    {
        var ruta = path;
        if (method.Equals("GET", StringComparison.OrdinalIgnoreCase) && ruta.Equals("/salud", StringComparison.OrdinalIgnoreCase))
            return true;

        return RutasPublicas.Any(rutaPublica =>
            method.Equals(rutaPublica.Method, StringComparison.OrdinalIgnoreCase)
            && System.Text.RegularExpressions.Regex.IsMatch(ruta, rutaPublica.Pattern,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant));
    }
}
