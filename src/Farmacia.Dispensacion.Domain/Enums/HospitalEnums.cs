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
    public const string Botiquin = "BOTIQUIN";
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

    // Nombres con los que Seguridad Informática dio de alta estos dos roles.
    public const string AuxiliarEnSeguridad = "FAR_AUXILIAR_FARMACIA";
    public const string SupervisorEnSeguridad = "FAR_SUPERVISOR_FARMACIA";
}

/// <summary>
/// Estados de validacion_clinica.reacciones_adversas (CHECK chk_estado_reaccion) y su equivalente en el contrato (FAR-11/FAR-12).
/// </summary>
public static class EstadoReaccionAdversa
{
    public const string Sospecha = "SOSPECHA";
    public const string EnRevision = "EN_REVISION";
    public const string Confirmada = "CONFIRMADA";
    public const string Descartada = "DESCARTADA";

    /// <summary>Valor del contrato para SOSPECHA y EN_REVISION.</summary>
    public const string EnEvaluacion = "EN_EVALUACION";

    public static string AApiDesdeBd(string estadoBd) => estadoBd is Sospecha or EnRevision ? EnEvaluacion : estadoBd;
}

/// <summary>
/// Gravedad de SRAM. El contrato usa MORTAL y la BD (CHECK chk_gravedad_reaccion) usa SERIA.
/// </summary>
public static class GravedadReaccionAdversa
{
    public const string Leve = "LEVE";
    public const string Moderada = "MODERADA";
    public const string Grave = "GRAVE";
    public const string Mortal = "MORTAL";
    public const string SeriaBd = "SERIA";

    public static readonly IReadOnlySet<string> ValoresApi = new HashSet<string> { Leve, Moderada, Grave, Mortal };

    public static string ABdDesdeApi(string gravedadApi) => gravedadApi == Mortal ? SeriaBd : gravedadApi;

    public static string AApiDesdeBd(string gravedadBd) => gravedadBd == SeriaBd ? Mortal : gravedadBd;
}

/// <summary>
/// Causalidad de la evaluación de farmacovigilancia (escala OMS-UMC).
/// </summary>
public static class CausalidadReaccionAdversa
{
    public const string Cierta = "CIERTA";
    public const string Probable = "PROBABLE";
    public const string Posible = "POSIBLE";
    public const string Improbable = "IMPROBABLE";
    public const string Condicional = "CONDICIONAL";
    public const string NoClasificable = "NO_CLASIFICABLE";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string>
    {
        Cierta, Probable, Posible, Improbable, Condicional, NoClasificable
    };
}

/// <summary>
/// Tipos de operación registrados en inventario.bitacora_intermodular.
/// </summary>
public static class TipoOperacionBitacora
{
    public const string SramRegistrada = "SRAM_REGISTRADA";
    public const string SramVinculoExpediente = "SRAM_VINCULO_EXPEDIENTE";
    public const string SramEvaluada = "SRAM_EVALUADA";
    public const string AlertaCadenaFrio = "ALERTA_CADENA_FRIO";
    public const string RecepcionLotes = "RECEPCION_LOTES";
    public const string ActaRechazoTecnico = "ACTA_RECHAZO_TECNICO";
    public const string BloqueoLote = "BLOQUEO_LOTE";
    public const string RetiroLote = "RETIRO_LOTE";
    public const string LiberacionLote = "LIBERACION_LOTE";
    public const string ReporteCaducidades = "REPORTE_CADUCIDADES";
    public const string BajaTecnica = "BAJA_TECNICA";
    public const string RequerimientoReposicion = "REQUERIMIENTO_REPOSICION";
    public const string AuditoriaLibroControl = "AUDITORIA_LIBRO_CONTROL";
    public const string RequerimientoDatosClinicos = "REQUERIMIENTO_DATOS_CLINICOS";
    public const string AlertaCondicionesAmbientales = "ALERTA_CONDICIONES_AMBIENTALES";
    public const string VerificacionFotoproteccion = "VERIFICACION_FOTOPROTECCION";
    public const string AuditoriaResguardo = "AUDITORIA_RESGUARDO";
    public const string AjustePosologico = "AJUSTE_POSOLOGICO";
    public const string EnvioIntermodular = "ENVIO_INTERMODULAR";
    public const string EstadoEnvioIntermodular = "ESTADO_ENVIO_INTERMODULAR";
    public const string AcuseEnvioIntermodular = "ACUSE_ENVIO_INTERMODULAR";
    public const string CatalogoMedicamentoActualizado = "CATALOGO_MEDICAMENTO_ACTUALIZADO";
    public const string ReglaClinicaActualizada = "REGLA_CLINICA_ACTUALIZADA";
    public const string AjusteInventarioFisico = "AJUSTE_INVENTARIO_FISICO";
    public const string TransferenciaInterna = "TRANSFERENCIA_INTERNA";
    public const string ConsumoCarroRojo = "CONSUMO_CARRO_ROJO";
    public const string AlternativaTerapeuticaPropuesta = "ALTERNATIVA_TERAPEUTICA_PROPUESTA";
    public const string AlternativaTerapeuticaAutorizada = "ALTERNATIVA_TERAPEUTICA_AUTORIZADA";
    public const string ValesDisponiblesCanje = "VALES_DISPONIBLES_CANJE";
    public const string DevolucionFisicaRecibida = "DEVOLUCION_FISICA_RECIBIDA";
}

/// <summary>
/// Norma de almacenamiento a temperatura ambiente controlada (15 a 25 °C) y humedad relativa (35 a 65 %).
/// </summary>
public static class NormaAmbiental
{
    public const decimal TemperaturaMinima = 15.0m;
    public const decimal TemperaturaMaxima = 25.0m;
    public const decimal HumedadMinima = 35.0m;
    public const decimal HumedadMaxima = 65.0m;

    /// <summary>Marca que distingue las lecturas ambientales de las de cadena de frío en condiciones_almacenamiento.</summary>
    public const string MarcaLectura = "[TIPO:AMBIENTE]";

    public const string TemperaturaFueraNorma = "TEMPERATURA_FUERA_NORMA";
    public const string HumedadFueraNorma = "HUMEDAD_FUERA_NORMA";

    public static IReadOnlyList<string> Evaluar(decimal? temperatura, decimal? humedad)
    {
        var alertas = new List<string>();
        if (temperatura is { } t && (t < TemperaturaMinima || t > TemperaturaMaxima))
        {
            alertas.Add(TemperaturaFueraNorma);
        }

        if (humedad is { } h && (h < HumedadMinima || h > HumedadMaxima))
        {
            alertas.Add(HumedadFueraNorma);
        }

        return alertas;
    }
}

public static class EstadoCondicionAmbiental
{
    public const string Conforme = "CONFORME";
    public const string Desviacion = "DESVIACION";
    public const string NoConforme = "NO_CONFORME";
}

/// <summary>
/// Tipo de resguardo físico de una existencia.
/// </summary>
public static class TipoResguardo
{
    public const string Anaquel = "ANAQUEL";
    public const string Boveda = "BOVEDA";
    public const string Refrigerador = "REFRIGERADOR";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Anaquel, Boveda, Refrigerador };
}

/// <summary>
/// Origen de un requerimiento intermodular (qué debe pedir Farmacia).
/// </summary>
public static class OrigenRequerimiento
{
    public const string BajaTecnica = "BAJA_TECNICA";
    public const string StockMinimo = "STOCK_MINIMO";
    public const string ValePendiente = "VALE_PENDIENTE";
    public const string DatosClinicos = "DATOS_CLINICOS";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { BajaTecnica, StockMinimo, ValePendiente, DatosClinicos };
}

/// <summary>
/// Estado de atención de un requerimiento intermodular.
/// </summary>
public static class EstadoRequerimiento
{
    public const string Pendiente = "PENDIENTE";
    public const string Enviado = "ENVIADO";
    public const string EnProceso = "EN_PROCESO";
    public const string Atendido = "ATENDIDO";
    public const string Cancelado = "CANCELADO";
    public const string Rechazado = "RECHAZADO";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Pendiente, Enviado, EnProceso, Atendido, Cancelado, Rechazado };

    public static readonly IReadOnlySet<string> Finales = new HashSet<string> { Atendido, Cancelado, Rechazado };

    /// <summary>Estados que el personal puede asignar a mano (RECHAZADO solo lo asigna Almacén al enviar).</summary>
    public static readonly IReadOnlySet<string> Asignables = new HashSet<string> { Enviado, EnProceso, Atendido, Cancelado };

    public static bool PuedeCambiar(string actual, string nuevo) => actual switch
    {
        Pendiente => nuevo is Enviado or EnProceso or Atendido or Cancelado,
        Enviado => nuevo is EnProceso or Atendido or Cancelado,
        EnProceso => nuevo is Atendido or Cancelado,
        _ => false
    };
}

public static class PrioridadRequerimiento
{
    public const string Baja = "BAJA";
    public const string Normal = "NORMAL";
    public const string Alta = "ALTA";
    public const string Urgente = "URGENTE";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Baja, Normal, Alta, Urgente };
}

/// <summary>
/// Módulos a los que Farmacia puede dirigir un requerimiento (criterio de CDU-21).
/// </summary>
public static class DestinoRequerimiento
{
    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { "ALM", "CE", "HOS", "QX", "URG" };
}

/// <summary>
/// Acciones sobre un lote por alerta sanitaria.
/// </summary>
public static class AccionLote
{
    public const string Bloquear = "BLOQUEAR";
    public const string Retirar = "RETIRAR";
    public const string Liberar = "LIBERAR";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Bloquear, Retirar, Liberar };
}

/// <summary>
/// Semáforo de caducidades: VERDE (más de 6 meses), AMARILLO (3 a 6 meses), ROJO (menos de 3 meses) y CADUCADO.
/// </summary>
public static class ColorSemaforo
{
    public const string Verde = "VERDE";
    public const string Amarillo = "AMARILLO";
    public const string Rojo = "ROJO";
    public const string Caducado = "CADUCADO";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Verde, Amarillo, Rojo, Caducado };

    public static string Clasificar(DateOnly fechaCaducidad, DateOnly hoy) =>
        fechaCaducidad < hoy ? Caducado
        : fechaCaducidad < hoy.AddMonths(3) ? Rojo
        : fechaCaducidad < hoy.AddMonths(6) ? Amarillo
        : Verde;
}

public static class MotivoBajaTecnica
{
    public const string Caducidad = "CADUCIDAD";
    public const string PerdidaCadenaFrio = "PERDIDA_CADENA_FRIO";
    public const string DanoFisico = "DANO_FISICO";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Caducidad, PerdidaCadenaFrio, DanoFisico };
}

/// <summary>
/// Tipos de asiento de controlados.libro_control (CHECK chk_tipo_registro_control).
/// </summary>
public static class TipoRegistroControl
{
    public const string Entrada = "ENTRADA";
    public const string Salida = "SALIDA";
    public const string Ajuste = "AJUSTE";
    public const string Devolucion = "DEVOLUCION";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Entrada, Salida, Ajuste, Devolucion };
}

public static class SentidoAjuste
{
    public const string Positivo = "POSITIVO";
    public const string Negativo = "NEGATIVO";
}

/// <summary>
/// Rango oficial de la red fría para biológicos e insulinas (2 °C a 8 °C).
/// </summary>
public static class RedFria
{
    public const decimal TemperaturaMinima = 2.0m;
    public const decimal TemperaturaMaxima = 8.0m;

    public static bool EnRango(decimal temperatura) => temperatura is >= TemperaturaMinima and <= TemperaturaMaxima;
}

public static class EstadoLecturaFrio
{
    public const string EnRango = "EN_RANGO";
    public const string ExcursionTermica = "EXCURSION_TERMICA";
    public const string SinTemperatura = "SIN_TEMPERATURA";
}

/// <summary>
/// Estados de la recepción técnica de lotes y de cada partida recibida.
/// </summary>
public static class EstadoRecepcion
{
    public const string Aceptada = "ACEPTADA";
    public const string AceptadaParcial = "ACEPTADA_PARCIAL";
    public const string Rechazada = "RECHAZADA";
}

/// <summary>
/// Estado del acuse de recepción hacia Almacén.
/// </summary>
public static class EstadoAcuseAlmacen
{
    public const string Enviado = "ENVIADO";
    public const string Pendiente = "PENDIENTE";
    public const string Rechazado = "RECHAZADO";
    public const string NoAplica = "NO_APLICA";
}

/// <summary>
/// Valores oficiales de validacion_clinica.reglas_interacciones.nivel_severidad en Hospitalin.sql.
/// </summary>
public static class SeveridadInteraccion
{
    public const string Leve = "LEVE";
    public const string Moderada = "MODERADA";
    public const string Grave = "GRAVE";
    public const string Contraindicada = "CONTRAINDICADA";
}

/// <summary>
/// Valores oficiales de validacion_clinica.evaluaciones_clinicas.resultado en Hospitalin.sql.
/// </summary>
public static class ResultadoEvaluacionClinica
{
    public const string Pendiente = "PENDIENTE";
    public const string Aprobada = "APROBADA";
    public const string RequiereRevision = "REQUIERE_REVISION";
    public const string Rechazada = "RECHAZADA";
}

public static class GrupoEtario
{
    public const string Adulto = "ADULTO";
    public const string Pediatrico = "PEDIATRICO";
    public const string Geriatrico = "GERIATRICO";

    public static readonly IReadOnlySet<string> Valores = new HashSet<string> { Adulto, Pediatrico, Geriatrico };
}

/// <summary>
/// Tipos de alerta de la validación de prescripción (CDU-11).
/// </summary>
public static class TipoAlertaPrescripcion
{
    public const string DosisExcedida = "DOSIS_EXCEDIDA";
    public const string DosisNoVerificable = "DOSIS_NO_VERIFICABLE";
    public const string ViaNoAutorizada = "VIA_NO_AUTORIZADA";
    public const string AltoRiesgo = "ALTO_RIESGO";
    public const string Lasa = "LASA";
}

public static class SeveridadAlertaPrescripcion
{
    public const string Critica = "CRITICA";
    public const string Informativa = "INFORMATIVA";
}

public static class PeriodoDosis
{
    public const string Dosis = "DOSIS";
    public const string Dia = "DIA";
}

/// <summary>
/// Clasificación de la función renal o hepática para el ajuste posológico (CDU-12).
/// </summary>
public static class FuncionOrganica
{
    public const string Normal = "NORMAL";
    public const string DisfuncionModerada = "DISFUNCION_MODERADA";
    public const string DisfuncionGrave = "DISFUNCION_GRAVE";
    public const string SinDatos = "SIN_DATOS";
}

public static class TipoAjustePosologico
{
    public const string Renal = "RENAL";
    public const string Hepatico = "HEPATICO";
}

public static class EstadoAjustePosologico
{
    public const string PendienteDecision = "PENDIENTE_DECISION";
    public const string SinAjuste = "SIN_AJUSTE";
    public const string SinDatos = "SIN_DATOS";
    public const string Aceptado = "ACEPTADO";
    public const string Rechazado = "RECHAZADO";
}

public static class DecisionAjustePosologico
{
    public const string Aceptada = "ACEPTADA";
    public const string Rechazada = "RECHAZADA";
}

/// <summary>De dónde salieron los laboratorios usados en el ajuste.</summary>
public static class OrigenLaboratorios
{
    public const string Expediente = "EXPEDIENTE";
    public const string Simulado = "SIMULADO";
    public const string Peticion = "PETICION";
    public const string NoDisponible = "NO_DISPONIBLE";
}
