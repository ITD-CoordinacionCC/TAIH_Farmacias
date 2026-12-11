namespace Farmacia.Web.Configuracion;

/// <summary>
/// Cómo llega la interfaz web a la API de Farmacia (sección <c>Api</c> de appsettings).
/// </summary>
public sealed class OpcionesApi
{
    public const string Seccion = "Api";

    /// <summary>URL base de Farmacia.Dispensacion.Api. El navegador nunca la llama: solo el servidor de la Web.</summary>
    public string UrlBase { get; set; } = "http://localhost:5109";

    /// <summary>Cuenta con la que la Web pide los tokens a <c>POST /api/auth/token</c>.</summary>
    public string ClientId { get; set; } = "farmacia";

    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Segundos de espera antes de dar la API por no disponible (sección 7 del contrato: 5 s).</summary>
    public int TiempoEsperaSegundos { get; set; } = 5;
}

/// <summary>
/// Usuario que puede entrar a la interfaz (sección <c>Usuarios</c>). Mientras Seguridad Informática no tenga su
/// API, las cuentas se configuran aquí; las de prueba solo existen en appsettings.Development.json.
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
