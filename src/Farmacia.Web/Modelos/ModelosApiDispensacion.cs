namespace Farmacia.Web.Modelos;

// DTOs para los flujos de Dispensación, Distribución e Interacciones (CDU-01 a CDU-10).

// CDU-01
public sealed record DerechoPacienteResultado(
    string PacienteUuid,
    string? NumeroCedula,
    string? NssCurp,
    bool Vigente,
    string Resultado,
    string TipoCobertura,
    string? FechaVencimiento,
    string FechaValidacion);

// FAR-2 (Stock rápido en ventanilla)
public sealed record ExistenciaRapida(
    string ClaveMedicamento,
    bool Disponible,
    int CantidadDisponible,
    IReadOnlyList<AlternativaExistencia>? Alternativas);

public sealed record AlternativaExistencia(
    string ClaveMedicamento,
    string NombreGenerico,
    int CantidadDisponible);

// CDU-02 / CDU-04 (Recetas y entrega)
public sealed record RecibirRecetaResultado(
    string FolioReceta,
    string Estado,
    IReadOnlyList<string> FoliosVales,
    IReadOnlyList<string> ObservacionesClinicas,
    string? MotivoRechazo);

public sealed record RecetaDetalle(
    string FolioReceta,
    string ModuloOrigen,
    string? FolioReferencia,
    string PacienteUuid,
    string Estado,
    int EntregasAutorizadas,
    int EntregasRealizadas,
    int SaldoPiezasRestante,
    IReadOnlyList<ValeResumenWeb> Vales,
    string FechaActualizacion);

public sealed record ValeResumenWeb(
    string FolioVale,
    string ClaveMedicamento,
    int CantidadPendiente,
    string Estado,
    string FechaVigencia);

public sealed record EntregaRecetaResultado(
    string FolioReceta,
    string EstadoReceta,
    string EstadoDispensacion,
    int PiezasEntregadas,
    string FechaEntrega);

// CDU-03 (Resurtibles)
public sealed record ResurtibleDetalle(
    string FolioReceta,
    string PacienteUuid,
    string Estado,
    bool EsResurtible,
    int EntregasAutorizadas,
    int EntregasRealizadas,
    int EntregasRestantes,
    bool Agotada,
    string FechaVigencia,
    IReadOnlyList<PartidaResurtibleWeb> Partidas);

public sealed record PartidaResurtibleWeb(
    string ClaveMedicamento,
    string DenominacionGenerica,
    int CantidadPorEntrega,
    int CantidadDispensadaAcumulada);

public sealed record EntregaResurtibleResultado(
    string FolioReceta,
    string Estado,
    int EntregaNumero,
    int EntregasAutorizadas,
    int EntregasRestantes,
    bool Agotada,
    IReadOnlyList<string> FoliosVales,
    string FechaEntrega);

// CDU-05 / CDU-06 (Vales)
public sealed record ValeDetalleWeb(
    string FolioVale,
    string CodigoBarras,
    string FolioReceta,
    string ClaveMedicamento,
    string DenominacionGenerica,
    int CantidadPendiente,
    string Estado,
    string FechaEmision,
    string FechaVigencia,
    bool Vencido);

public sealed record CanjeValeResultado(
    string FolioVale,
    string EstadoVale,
    string FolioReceta,
    string EstadoReceta,
    int CantidadEntregada,
    int CantidadRestantePendiente,
    string FechaCanje);

// CDU-07 / CDU-08 (Urgencias y Despachos Hospitalarios)
public sealed record SolicitudUrgenteResultado(
    string FolioDespacho,
    string Estado);

public sealed record ConciliacionUrgenciaResultado(
    string FolioDespacho,
    string EstadoConciliacion,
    string FechaConciliacion);

public sealed record DespachoHospitalarioResultado(
    string FolioDespacho,
    string Estado,
    IReadOnlyList<string>? ObservacionesClinicas);

public sealed record EstadoDespachoWeb(
    string FolioDespacho,
    string ModuloOrigen,
    string? FolioReferencia,
    string TipoDespacho,
    string Estado,
    string FechaDespacho,
    string? PrecintoId = null,
    string? EstadoConciliacion = null,
    string? AnestesiologoUuid = null,
    string? TipoIntervencion = null,
    string? EstadoConciliacionKit = null,
    IReadOnlyList<PartidaDespachoWebEstado>? Partidas = null);

public sealed record PartidaDespachoWebEstado(
    string ClaveMedicamento,
    string DenominacionGenerica,
    int Cantidad,
    bool EsControlado,
    string? DetalleClinico);

public sealed record ConfirmarSalidaDespachoResultado(
    string FolioDespacho,
    string Estado,
    string FechaDespacho);

public sealed record ConciliarConsumoKitResultado(string FolioDespacho, string Estado, string FechaConciliacion);

// CDU-09 (Devoluciones)
public sealed record DevolucionResultado(
    string FolioDevolucion,
    string Estado);

// CDU-10 (Interacciones y Duplicidades)
public sealed record EvaluacionInteraccionesResultado(
    string PacienteUuid,
    string? FolioReceta,
    string Resultado,
    bool TieneAlertas,
    IReadOnlyList<AlertaInteraccionWeb> Interacciones,
    IReadOnlyList<AlertaDuplicidadWeb> Duplicidades,
    IReadOnlyList<string> ObservacionesClinicas,
    string FechaEvaluacion);

public sealed record AlertaInteraccionWeb(
    string ClaveMedicamentoA,
    string NombreMedicamentoA,
    string ClaveMedicamentoB,
    string NombreMedicamentoB,
    string Severidad,
    string Descripcion,
    string? Recomendacion,
    string OrigenComparacion);

public sealed record AlertaDuplicidadWeb(
    string ClaveMedicamento,
    string NombreMedicamento,
    string OrigenDuplicidad,
    string? FolioRecetaPrevia);

public sealed record EvaluacionClinicaHistorialWeb(
    string FolioReceta,
    string PacienteUuid,
    string Resultado,
    bool InteraccionesDetectadas,
    bool DuplicidadesDetectadas,
    string? Observaciones,
    string? EvaluadoPor,
    string FechaEvaluacion);

public sealed record ReglaInteraccionWeb(
    string ClaveMedicamentoA,
    string NombreMedicamentoA,
    string ClaveMedicamentoB,
    string NombreMedicamentoB,
    string Severidad,
    string Descripcion,
    string? Recomendacion,
    bool Activa);
