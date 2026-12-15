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
        if (ruta.Equals("/hubs/eventos", StringComparison.OrdinalIgnoreCase)
            && method.Equals("GET", StringComparison.OrdinalIgnoreCase))
            return true;
        if (ruta.Equals("/hubs/eventos/negotiate", StringComparison.OrdinalIgnoreCase)
            && method.Equals("POST", StringComparison.OrdinalIgnoreCase))
            return true;

        return RutasPublicas.Any(rutaPublica =>
            method.Equals(rutaPublica.Method, StringComparison.OrdinalIgnoreCase)
            && System.Text.RegularExpressions.Regex.IsMatch(ruta, rutaPublica.Pattern,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant));
    }
}
