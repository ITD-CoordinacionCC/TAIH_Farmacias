using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Navegacion;

namespace Farmacia.Web.TiempoReal;

/// <summary>Evento tal como lo publica la API en /hubs/eventos (sin detalle clínico).</summary>
public sealed record EventoApi(
    long BitacoraId,
    string TipoOperacion,
    string ModuloOrigen,
    string ModuloDestino,
    string? ReferenciaId,
    DateTimeOffset Fecha);

/// <summary>Lo que recibe el navegador: texto para el aviso y la pantalla donde se ve el detalle.</summary>
public sealed record AvisoWeb(
    string TipoOperacion,
    string Texto,
    string Pagina,
    string? ReferenciaId,
    DateTimeOffset Fecha);

/// <summary>
/// Traduce cada tipo de evento de la bitácora a un aviso legible y decide quién lo recibe: los roles que pueden abrir
/// la pantalla correspondiente del menú. Así un aviso nunca lleva a una pantalla que el usuario no puede ver.
/// </summary>
public static class DestinatariosEvento
{
    private const string PaginaPorOmision = "/Abasto/BitacoraEnvios";

    private static readonly Dictionary<string, (string Texto, string Pagina)> Avisos = new(StringComparer.OrdinalIgnoreCase)
    {
        [TipoOperacionBitacora.ValesDisponiblesCanje] = ("Hay vales listos para canje: ya ingresó el medicamento.", "/Dispensacion/Vales"),
        [TipoOperacionBitacora.RecepcionLotes] = ("Se registró una recepción de lotes.", "/Abasto/RecepcionLotes"),
        [TipoOperacionBitacora.ActaRechazoTecnico] = ("Se levantó un acta de rechazo técnico en recepción.", "/Abasto/RecepcionLotes"),
        [TipoOperacionBitacora.RequerimientoReposicion] = ("Hay un requerimiento de reposición nuevo o actualizado.", "/Abasto/Requerimientos"),
        [TipoOperacionBitacora.RequerimientoDatosClinicos] = ("Se pidieron datos clínicos a otro módulo.", "/Abasto/Requerimientos"),
        [TipoOperacionBitacora.EnvioIntermodular] = ("Farmacia envió un registro a otro módulo.", PaginaPorOmision),
        [TipoOperacionBitacora.EstadoEnvioIntermodular] = ("Cambió el estado de un envío a otro módulo.", PaginaPorOmision),
        [TipoOperacionBitacora.AcuseEnvioIntermodular] = ("Otro módulo acusó recibo de un envío.", PaginaPorOmision),
        [TipoOperacionBitacora.ReporteCaducidades] = ("Se actualizó el semáforo de caducidades.", "/Inventario/Caducidades"),
        [TipoOperacionBitacora.BloqueoLote] = ("Se bloqueó un lote.", "/Inventario/BloqueoLotes"),
        [TipoOperacionBitacora.RetiroLote] = ("Se retiró un lote.", "/Inventario/BloqueoLotes"),
        [TipoOperacionBitacora.LiberacionLote] = ("Se liberó un lote.", "/Inventario/BloqueoLotes"),
        [TipoOperacionBitacora.BajaTecnica] = ("Se registró una baja técnica.", "/Inventario/BajasTecnicas"),
        [TipoOperacionBitacora.AlertaCadenaFrio] = ("Alerta de cadena de frío: lectura fuera de rango.", "/Inventario/CadenaFrio"),
        [TipoOperacionBitacora.AlertaCondicionesAmbientales] = ("Alerta de condiciones ambientales.", "/Inventario/CondicionesAmbientales"),
        [TipoOperacionBitacora.VerificacionFotoproteccion] = ("Se registró una verificación de fotoprotección.", "/Inventario/CondicionesAmbientales"),
        [TipoOperacionBitacora.AjusteInventarioFisico] = ("Se ajustó el inventario tras una auditoría física.", "/Inventario/Auditorias"),
        [TipoOperacionBitacora.TransferenciaInterna] = ("Se registró un traspaso interno.", "/Inventario/Traspasos"),
        [TipoOperacionBitacora.ConsumoCarroRojo] = ("Se registró un consumo de carro rojo.", "/Inventario/Traspasos"),
        [TipoOperacionBitacora.CatalogoMedicamentoActualizado] = ("Se actualizó el catálogo de medicamentos.", "/Inventario/Catalogo"),
        [TipoOperacionBitacora.AuditoriaLibroControl] = ("Movimiento en el libro de narcóticos.", "/Controlados/LibroControl"),
        [TipoOperacionBitacora.AuditoriaResguardo] = ("Movimiento en custodias y resguardos.", "/Controlados/Resguardos"),
        [TipoOperacionBitacora.SramRegistrada] = ("Se registró una sospecha de reacción adversa.", "/Farmacovigilancia/ReaccionesAdversas"),
        [TipoOperacionBitacora.SramVinculoExpediente] = ("Una reacción adversa se vinculó al expediente.", "/Farmacovigilancia/ReaccionesAdversas"),
        [TipoOperacionBitacora.SramEvaluada] = ("Se evaluó una reacción adversa.", "/Farmacovigilancia/ReaccionesAdversas"),
        [TipoOperacionBitacora.AjustePosologico] = ("Hay un ajuste posológico registrado.", "/ValidacionClinica/AjustePosologico"),
        [TipoOperacionBitacora.ReglaClinicaActualizada] = ("Se actualizó una regla clínica.", "/ValidacionClinica/ReglasClinicas"),
        [TipoOperacionBitacora.AlternativaTerapeuticaPropuesta] = ("Se propuso una alternativa terapéutica.", "/ValidacionClinica/Alternativas"),
        [TipoOperacionBitacora.AlternativaTerapeuticaAutorizada] = ("Se autorizó una alternativa terapéutica.", "/ValidacionClinica/Alternativas"),
        [TipoOperacionBitacora.DevolucionFisicaRecibida] = ("Se recibió una devolución física.", "/Hospitalizacion/Devoluciones")
    };

    /// <summary>Aviso para el navegador y los roles que lo reciben. Un tipo nuevo cae en la bitácora de envíos.</summary>
    public static (AvisoWeb Aviso, IReadOnlyList<string> Roles) Resolver(EventoApi evento)
    {
        var (texto, pagina) = Avisos.TryGetValue(evento.TipoOperacion, out var conocido)
            ? conocido
            : ($"Nuevo evento en la bitácora: {evento.TipoOperacion}.", PaginaPorOmision);

        var opcion = Menu.Opciones.FirstOrDefault(o => o.Pagina == pagina)
                     ?? Menu.Opciones.First(o => o.Pagina == PaginaPorOmision);
        var roles = opcion.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return (new AvisoWeb(evento.TipoOperacion, texto, opcion.Pagina, evento.ReferenciaId, evento.Fecha), roles);
    }
}
