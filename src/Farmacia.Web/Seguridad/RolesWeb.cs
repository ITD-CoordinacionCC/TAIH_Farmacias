using System.Security.Claims;
using Farmacia.Dispensacion.Domain.Enums;

namespace Farmacia.Web.Seguridad;

/// <summary>
/// Qué roles ven cada pantalla. Copia la autorización de cada controlador de la API para no mostrar
/// pantallas que la API rechazaría con 403.
/// </summary>
public static class RolesWeb
{
    private const string Aux = RolesFarmacia.Auxiliar;
    private const string Farm = RolesFarmacia.Farmaceutico;
    private const string Resp = RolesFarmacia.ResponsableSanitario;
    private const string Sup = RolesFarmacia.Supervisor;

    public const string Todos = $"{Aux},{Farm},{Resp},{Sup}";

    // Dispensación y ventanilla (CDU-01 a CDU-06)
    public const string DispensacionVentanilla = $"{Aux},{Farm},{Sup}";

    // Distribución hospitalaria (CDU-07 a CDU-09)
    public const string DistribucionHospitalaria = $"{Aux},{Farm},{Sup}";
    public const string Devoluciones = Todos;

    // Validación clínica
    public const string Interacciones = Todos;
    public const string ValidacionPrescripcion = $"{Farm},{Sup}";
    public const string AjustePosologico = $"{Farm},{Sup}";
    public const string DecidirAjuste = Farm;

    // Medicamentos controlados
    public const string LibroControl = $"{Resp},{Sup}";
    public const string RegistrarAsientoLibro = Resp;
    public const string Resguardos = $"{Resp},{Sup}";
    public const string AsignarCustodia = Resp;

    // Farmacovigilancia
    public const string ReaccionesAdversas = Farm;

    // Inventario
    public const string BloqueoLotes = Sup;
    public const string CadenaFrio = $"{Aux},{Farm},{Sup}";
    public const string CondicionesAmbientales = Todos;
    public const string Caducidades = $"{Aux},{Farm},{Sup}";
    public const string BajasTecnicas = Sup;

    // Abasto
    public const string Requerimientos = Todos;
    public const string GestionarRequerimientos = $"{Aux},{Sup}";
    public const string RecepcionLotes = $"{Aux},{Sup}";

    /// <summary>Indica si el usuario tiene alguno de los roles de la lista separada por comas.</summary>
    public static bool Tiene(ClaimsPrincipal usuario, string roles) =>
        roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(usuario.IsInRole);

    public static string Nombre(string? rol) => rol switch
    {
        Aux => "Auxiliar de farmacia",
        Farm => "Farmacéutico",
        Resp => "Responsable sanitario",
        Sup => "Supervisor",
        _ => rol ?? string.Empty
    };
}
