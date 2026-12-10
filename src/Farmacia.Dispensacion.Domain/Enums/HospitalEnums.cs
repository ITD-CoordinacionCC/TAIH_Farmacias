namespace Farmacia.Dispensacion.Domain.Enums;

/// <summary>
/// Valores oficiales de estados y catálogos alineados con Hospitalin.sql y CONTRATO-HOSPITAL.md.
/// </summary>
public static class EstadoReceta
{
    public const string Recibida = "RECIBIDA";
    public const string EnValidacion = "EN_VALIDACION";
    public const string ListaParaRecoger = "LISTA_PARA_RECOGER";
    public const string ParcialConVale = "PARCIAL_CON_VALE";
    public const string Rechazada = "RECHAZADA";
    public const string Entregada = "ENTREGADA";
    public const string Cancelada = "CANCELADA";
    public const string Vencida = "VENCIDA";
}

public static class OrigenReceta
{
    public const string ConsultaExterna = "CONSULTA_EXTERNA";
    public const string Urgencias = "URGENCIAS";
    public const string Hospitalizacion = "HOSPITALIZACION";
    public const string Otro = "OTRO";

    public static string MapearDesdeCodigoModulo(string moduloOrigen) =>
        moduloOrigen.Trim().ToUpperInvariant() switch
        {
            "CE" => ConsultaExterna,
            "URG" => Urgencias,
            "HOS" => Hospitalizacion,
            _ => Otro
        };
}

public static class EstadoDispensacion
{
    public const string EnProceso = "EN_PROCESO";
    public const string ListaParaRecoger = "LISTA_PARA_RECOGER";
    public const string ParcialConVale = "PARCIAL_CON_VALE";
    public const string Entregada = "ENTREGADA";
    public const string Rechazada = "RECHAZADA";
    public const string Cancelada = "CANCELADA";
}

public static class EstadoVale
{
    public const string Pendiente = "PENDIENTE";
    public const string Canjeado = "CANJEADO";
    public const string Vencido = "VENCIDO";
    public const string Cancelado = "CANCELADO";
}

public static class ResultadoDerecho
{
    public const string Autorizado = "AUTORIZADO";
    public const string Rechazado = "RECHAZADO";
    public const string Pendiente = "PENDIENTE";
}

public static class EstadoLote
{
    public const string Activo = "ACTIVO";
    public const string Bloqueado = "BLOQUEADO";
    public const string Agotado = "AGOTADO";
    public const string Retirado = "RETIRADO";
}

public static class TipoMovimientoInventario
{
    public const string Entrada = "ENTRADA";
    public const string Salida = "SALIDA";
    public const string Ajuste = "AJUSTE";
    public const string Devolucion = "DEVOLUCION";
    public const string Transferencia = "TRANSFERENCIA";
}

public static class TipoDespachoHospitalario
{
    public const string Sdu = "SDU";
    public const string KitQuirurgico = "KIT_QUIRURGICO";
    public const string CarroRojo = "CARRO_ROJO";
    public const string Imagenologia = "IMAGENOLOGIA";
    public const string BancoSangre = "BANCO_SANGRE";
    public const string Urgente = "URGENTE";
}

public static class EstadoDespacho
{
    public const string Solicitado = "SOLICITADO";
    public const string EnPreparacion = "EN_PREPARACION";
    public const string Despachado = "DESPACHADO";
    public const string Recibido = "RECIBIDO";
    public const string Cancelado = "CANCELADO";
}

public static class EstadoDevolucion
{
    public const string Registrada = "REGISTRADA";
    public const string EnRevision = "EN_REVISION";
    public const string Aceptada = "ACEPTADA";
    public const string Rechazada = "RECHAZADA";
    public const string Conciliada = "CONCILIADA";
}

public static class CondicionDevolucion
{
    public const string Integro = "INTEGRO";
    public const string Danado = "DANADO";
    public const string Caducado = "CADUCADO";
    public const string NoApto = "NO_APTO";
}

public static class PrioridadUrgente
{
    public const string Stat = "STAT";
    public const string Alta = "ALTA";
    public const string Normal = "NORMAL";
}

public static class EstadoSolicitudUrgente
{
    public const string Solicitada = "SOLICITADA";
    public const string EnProceso = "EN_PROCESO";
    public const string Despachada = "DESPACHADA";
    public const string Rechazada = "RECHAZADA";
    public const string Cancelada = "CANCELADA";
}

/// <summary>
/// Roles RBAC oficiales definidos para Seguridad Informática (prefijo FAR_ + SERVICIO).
/// </summary>
public static class RolesFarmacia
{
    public const string Auxiliar = "FAR_AUXILIAR";
    public const string Farmaceutico = "FAR_FARMACEUTICO";
    public const string ResponsableSanitario = "FAR_RESPONSABLE_SANITARIO";
    public const string Supervisor = "FAR_SUPERVISOR";
    public const string Servicio = "SERVICIO";
}
