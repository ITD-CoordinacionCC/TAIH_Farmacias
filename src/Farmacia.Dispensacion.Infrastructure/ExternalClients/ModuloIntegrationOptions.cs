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

public sealed class ModuloEndpointOptions
{
    public string UrlBase { get; set; } = string.Empty;
    public string Modo { get; set; } = "Simulado";
    public string? RutaConsulta { get; set; }
}

public sealed class ModulosOptions
{
    public const string SectionName = "Modulos";

    public ModuloEndpointOptions Seguridad { get; set; } = new() { UrlBase = "http://localhost:5108", Modo = "Simulado" };
    public ModuloEndpointOptions TrabajoSocial { get; set; } = new() { UrlBase = "http://localhost:5080", Modo = "Simulado" };
    public ModuloEndpointOptions Almacen { get; set; } = new() { UrlBase = "http://localhost:5101", Modo = "Simulado" };
    public ModuloEndpointOptions Expediente { get; set; } = new() { UrlBase = "http://localhost:5104", Modo = "Simulado" };
}
