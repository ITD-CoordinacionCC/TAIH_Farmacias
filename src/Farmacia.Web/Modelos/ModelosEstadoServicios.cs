namespace Farmacia.Web.Modelos;

/// <summary>Un servicio tal como lo reporta <c>GET /api/estado-servicios</c>, o como lo revisa la propia web.</summary>
public sealed record ServicioEstado(
    string Clave,
    string Nombre,
    string Tipo,
    string Estado,
    long? LatenciaMs,
    DateTimeOffset? RevisadoEn,
    string Detalle);

/// <summary>Estados del panel de disponibilidad.</summary>
public static class EstadosServicio
{
    public const string Disponible = "DISPONIBLE";
    public const string SinRespuesta = "SIN_RESPUESTA";
    public const string Simulado = "SIMULADO";

    /// <summary>La API interna no contesta, así que no hay quién revise las bases ni los módulos.</summary>
    public const string SinDatos = "SIN_DATOS";

    public static string Texto(string estado) => estado switch
    {
        Disponible => "Disponible",
        SinRespuesta => "Sin respuesta",
        Simulado => "Simulado",
        _ => "Sin datos"
    };

    public static string ClaseEtiqueta(string estado) => estado switch
    {
        Disponible => "text-bg-success",
        SinRespuesta => "text-bg-danger",
        Simulado => "text-bg-info",
        _ => "text-bg-secondary"
    };
}

/// <summary>Claves de los módulos externos, las mismas que usa la API.</summary>
public static class ModulosExternos
{
    public const string Seguridad = "seguridad";
    public const string Almacen = "almacen";
    public const string Expediente = "expediente";
    public const string TrabajoSocial = "trabajo-social";
}

/// <summary>Foto del panel: los servicios de Farmacia, los de otros módulos y el estado general.</summary>
public sealed record PanelServicios(IReadOnlyList<ServicioEstado> Servicios, DateTimeOffset Consultado)
{
    public IEnumerable<ServicioEstado> Propios => Servicios.Where(s => s.Tipo == "PROPIO");

    public IEnumerable<ServicioEstado> Externos => Servicios.Where(s => s.Tipo == "EXTERNO");

    public IReadOnlyList<ServicioEstado> SinRespuesta => Servicios.Where(s => s.Estado == EstadosServicio.SinRespuesta).ToList();

    public int Simulados => Servicios.Count(s => s.Estado == EstadosServicio.Simulado);

    public ServicioEstado? Buscar(string clave) => Servicios.FirstOrDefault(s => s.Clave == clave);

    /// <summary>SIN_RESPUESTA si algo no contesta; SIMULADO si todo contesta pero hay módulos simulados; si no, DISPONIBLE.</summary>
    public string EstadoGeneral =>
        SinRespuesta.Count > 0 ? EstadosServicio.SinRespuesta
        : Simulados > 0 ? EstadosServicio.Simulado
        : EstadosServicio.Disponible;
}
