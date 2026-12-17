using Farmacia.Web.Modelos;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Syntax;

namespace Farmacia.Web.Servicios;

/// <summary>
/// El reporte de dependencias (<c>docs/dependencias.md</c>) en HTML, para mostrarlo en Sistema › Estado de servicios.
/// Es el mismo archivo del repositorio, incrustado al compilar: no hay una copia que mantener.
/// </summary>
public static class ReporteDependencias
{
    private const string Recurso = "Farmacia.Web.Docs.dependencias.md";

    /// <summary>Ancla de la sección de cada módulo del hospital, para enlazarla desde su renglón del panel.</summary>
    public static readonly IReadOnlyDictionary<string, string> AnclaPorModulo = new Dictionary<string, string>
    {
        [ModulosExternos.Seguridad] = "seguridad-informática-seg",
        [ModulosExternos.Almacen] = "almacén-general-alm",
        [ModulosExternos.Expediente] = "expediente-clínico-exp",
        [ModulosExternos.TrabajoSocial] = "trabajo-social-ts"
    };

    private static readonly Lazy<string> Html = new(Convertir);

    /// <summary>El reporte en HTML. Se convierte una sola vez: el archivo no cambia mientras corre la web.</summary>
    public static string ComoHtml() => Html.Value;

    private static string Convertir()
    {
        using var flujo = typeof(ReporteDependencias).Assembly.GetManifestResourceStream(Recurso)
            ?? throw new InvalidOperationException($"Falta el recurso incrustado {Recurso} (docs/dependencias.md).");
        using var lector = new StreamReader(flujo);

        // Sin HTML crudo; las tablas con las clases de Bootstrap y los títulos con la misma ancla que en GitHub, para
        // que funcionen los enlaces internos del reporte.
        var pipeline = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
            .UseBootstrap()
            .DisableHtml()
            .Build();
        var documento = Markdown.Parse(lector.ReadToEnd(), pipeline);

        // La página ya tiene su título (h1): el del reporte pasa a h2 y los demás bajan un nivel.
        foreach (var titulo in documento.Descendants<HeadingBlock>())
        {
            titulo.Level = Math.Min(titulo.Level + 1, 6);
        }

        // Las tablas son anchas: en pantallas chicas se desplazan dentro de su tarjeta.
        return documento.ToHtml(pipeline)
            .Replace("<table", "<div class=\"table-responsive\"><table", StringComparison.Ordinal)
            .Replace("</table>", "</table></div>", StringComparison.Ordinal);
    }
}
