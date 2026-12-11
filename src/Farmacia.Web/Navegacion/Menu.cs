using System.Security.Claims;
using Farmacia.Web.Seguridad;

namespace Farmacia.Web.Navegacion;

public sealed record OpcionMenu(string Grupo, string Titulo, string Pagina, string Cdu, string Descripcion, string Roles);

/// <summary>Pantallas de la interfaz. El menú y la página de inicio muestran solo las que permite el rol.</summary>
public static class Menu
{
    public static readonly IReadOnlyList<OpcionMenu> Opciones =
    [
        new("Validación clínica", "Validar prescripción", "/ValidacionClinica/Prescripcion", "CDU-11",
            "Dosis máxima, vía de administración, alto riesgo y LASA.", RolesWeb.ValidacionPrescripcion),
        new("Validación clínica", "Ajuste posológico", "/ValidacionClinica/AjustePosologico", "CDU-12",
            "Ajuste de dosis por falla renal o hepática.", RolesWeb.AjustePosologico),
        new("Medicamentos controlados", "Libro de narcóticos", "/Controlados/LibroControl", "CDU-13",
            "Asientos inmutables con saldo continuo.", RolesWeb.LibroControl),
        new("Medicamentos controlados", "Custodias y resguardos", "/Controlados/Resguardos", "CDU-18",
            "Responsable de bóveda y ubicación física de los lotes.", RolesWeb.Resguardos),
        new("Farmacovigilancia", "Reacciones adversas (SRAM)", "/Farmacovigilancia/ReaccionesAdversas", "CDU-14",
            "Registro, consulta y evaluación de sospechas.", RolesWeb.ReaccionesAdversas),
        new("Inventario", "Semáforo de caducidades", "/Inventario/Caducidades", "CDU-19",
            "Lotes por color según los días para caducar.", RolesWeb.Caducidades),
        new("Inventario", "Bloqueo de lotes", "/Inventario/BloqueoLotes", "CDU-15",
            "Bloqueo, retiro y liberación por alerta sanitaria.", RolesWeb.BloqueoLotes),
        new("Inventario", "Cadena de frío", "/Inventario/CadenaFrio", "CDU-17",
            "Lecturas de temperatura y excursiones térmicas.", RolesWeb.CadenaFrio),
        new("Inventario", "Condiciones ambientales", "/Inventario/CondicionesAmbientales", "CDU-18",
            "Temperatura, humedad, iluminación y fotoprotección.", RolesWeb.CondicionesAmbientales),
        new("Inventario", "Bajas técnicas", "/Inventario/BajasTecnicas", "CDU-20",
            "Baja por caducidad, pérdida de frío o daño.", RolesWeb.BajasTecnicas),
        new("Abasto", "Requerimientos", "/Abasto/Requerimientos", "CDU-21",
            "Lo que Farmacia debe pedir a Almacén y a otros módulos.", RolesWeb.Requerimientos),
        new("Abasto", "Recepción de lotes", "/Abasto/RecepcionLotes", "CDU-26",
            "Recepción técnica de lo que surte Almacén.", RolesWeb.RecepcionLotes)
    ];

    public static IEnumerable<OpcionMenu> Para(ClaimsPrincipal usuario) =>
        Opciones.Where(o => RolesWeb.Tiene(usuario, o.Roles));
}
