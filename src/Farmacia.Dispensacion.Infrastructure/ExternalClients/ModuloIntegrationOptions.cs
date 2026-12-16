namespace Farmacia.Dispensacion.Infrastructure.ExternalClients;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Emisor { get; set; } = "hospital-seguridad";
    public string Audiencia { get; set; } = "hospital-api";
    public string Llave { get; set; } = string.Empty;
    public int MinutosVigencia { get; set; } = 60;

    public string ObtenerLlaveEfectiva() =>
        string.IsNullOrWhiteSpace(Llave)
            ? "dev-local-hospitalin-tai-farmacia-jwt-key-no-produccion-minimo-64-caracteres-2026"
            : Llave;
}

/// <summary>Credenciales con las que Farmacia pide su token de servicio a Seguridad Informática.</summary>
public sealed class CuentaServicioOptions
{
    public const string SectionName = "CuentaServicio";

    public string ClientId { get; set; } = "farmacia";
    public string ClientSecret { get; set; } = string.Empty;
}

public sealed class ModuloEndpointOptions
{
    public string UrlBase { get; set; } = string.Empty;
    public string Modo { get; set; } = "Simulado";
    public string? RutaConsulta { get; set; }

    /// <summary>
    /// Ruta que consulta el panel de disponibilidad (por omisión <c>/</c>). El contrato no define una ruta de salud común:
    /// cualquier respuesta HTTP cuenta como disponible.
    /// </summary>
    public string? RutaSalud { get; set; }

    /// <summary>UUID del área solicitante de Farmacia ante el módulo destino (claim area_id y areaSolicitanteId).</summary>
    public string? AreaId { get; set; }

    /// <summary>UUID que identifica a la cuenta de servicio de Farmacia en el claim sub, cuando el destino lo exige.</summary>
    public string? SolicitanteUuid { get; set; }

    /// <summary>Código con el que Farmacia se identifica como origen, si el destino espera uno distinto de FAR.</summary>
    public string? ModuloOrigen { get; set; }

    /// <summary>Permisos que el módulo destino valida con el claim permiso.</summary>
    public string[] Permisos { get; set; } = [];
}

public sealed class ModulosOptions
{
    public const string SectionName = "Modulos";

    public ModuloEndpointOptions Seguridad { get; set; } = new() { UrlBase = "http://localhost:5089", Modo = "Simulado" };
    public ModuloEndpointOptions TrabajoSocial { get; set; } = new() { UrlBase = "http://localhost:5080", Modo = "Simulado" };
    public ModuloEndpointOptions Almacen { get; set; } = new()
    {
        UrlBase = "http://localhost:5101",
        Modo = "Simulado",
        AreaId = "00000000-0000-4000-8000-000000005109",
        SolicitanteUuid = "00000000-0000-4000-8000-000000005109",
        Permisos = ["almacen.solicitudes.crear", "almacen.solicitudes.seguimiento", "almacen.solicitudes.recibir"]
    };
    public ModuloEndpointOptions Expediente { get; set; } = new() { UrlBase = "http://localhost:5104", Modo = "Simulado" };
}
