namespace Farmacia.Web.Configuracion;

/// <summary>
/// Cómo llega la interfaz web a la API de Farmacia (sección <c>Api</c> de appsettings).
/// </summary>
public sealed class OpcionesApi
{
    public const string Seccion = "Api";

    /// <summary>URL base de Farmacia.Dispensacion.Api. El navegador nunca la llama: solo el servidor de la Web.</summary>
    public string UrlBase { get; set; } = "http://localhost:5109";

    /// <summary>
    /// <c>/salud</c> de la API externa (la que usan los otros módulos), para mostrarla en el panel de disponibilidad.
    /// Vacía cuando una sola API atiende a todos, como al correrla sin Docker.
    /// </summary>
    public string UrlSaludExterna { get; set; } = string.Empty;

    /// <summary>Instancias API cuyas notificaciones deben retransmitirse a los navegadores.</summary>
    public List<string> UrlsEventos { get; set; } = [];

    /// <summary>Cuenta con la que la Web pide los tokens a <c>POST /api/auth/token</c>.</summary>
    public string ClientId { get; set; } = "farmacia";

    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Segundos de espera antes de dar la API por no disponible (sección 7 del contrato: 5 s).</summary>
    public int TiempoEsperaSegundos { get; set; } = 5;

    /// <summary>
    /// Escucha los eventos de la API en <c>/hubs/eventos</c> y los reenvía a los navegadores conectados.
    /// Apagarlo no afecta las pantallas: solo dejan de llegar los avisos en vivo.
    /// </summary>
    public bool TiempoReal { get; set; } = true;
}

/// <summary>
/// Cuenta local de demostración; solo se usa cuando el SSO está apagado.
/// Al activar Seguridad:Sso:Habilitado, la identidad y los roles vienen del token validado de Seguridad.
/// </summary>
public sealed class UsuarioWeb
{
    public string Usuario { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;
    public string PersonalUuid { get; set; } = string.Empty;

    /// <summary>Hash con el formato <c>PBKDF2$iteraciones$sal$hash</c> (ver <see cref="Seguridad.HashContrasena"/>).</summary>
    public string ContrasenaHash { get; set; } = string.Empty;
}

/// <summary>Catálogos locales que la API no expone (sección <c>Catalogos</c>).</summary>
public sealed class OpcionesCatalogos
{
    public const string Seccion = "Catalogos";

    /// <summary>Nombres de los almacenes de Farmacia, tal como los guarda la base.</summary>
    public List<string> Almacenes { get; set; } = [];
}
