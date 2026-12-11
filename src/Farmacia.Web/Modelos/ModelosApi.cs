namespace Farmacia.Web.Modelos;

// Respuestas de Farmacia.Dispensacion.Api (contenido de data.attributes). Solo llevan los campos que muestra la
// interfaz; las fechas llegan como texto ISO 8601 sin zona, como pide el contrato.

public sealed record MedicamentoCatalogo(
    string ClaveMedicamento,
    string? DenominacionGenerica,
    string? Concentracion,
    string? Presentacion,
    IReadOnlyList<string>? ViasAdministracion,
    bool EsControlado,
    string? FraccionControlado,
    bool RequiereRedFria,
    bool AltoRiesgo,
    bool Activo)
{
    public string Descripcion => $"{DenominacionGenerica} {Concentracion} · {Presentacion} ({ClaveMedicamento})".Trim();
}

public sealed record LoteSemaforo(
    string ClaveMedicamento,
    string? NombreGenerico,
    string NumeroLote,
    string? FechaCaducidad,
    int DiasParaCaducar,
    string Color,
    string? Almacen,
    string? UbicacionFisica,
    int CantidadExistente,
    int CantidadDisponible);

// CDU-11
public sealed record ValidacionPrescripcionResultado(
    string? FolioReceta,
    string GrupoEtario,
    string Resultado,
    bool DosisValidada,
    bool ViaValidada,
    bool AlertasLasaDetectadas,
    IReadOnlyList<AlertaPrescripcion> Alertas);

public sealed record AlertaPrescripcion(
    string ClaveMedicamento,
    string? NombreMedicamento,
    string Tipo,
    string Severidad,
    string Mensaje,
    string? MedicamentoSimilar,
    string? MedidaPrevencion);

// CDU-12
public sealed record AjustePosologico(
    string? FolioAjuste,
    string FolioReceta,
    string Estado,
    string? OrigenLaboratorios,
    string? FuncionRenal,
    string? FuncionHepatica,
    Laboratorios? Laboratorios,
    IReadOnlyList<SugerenciaAjuste>? Sugerencias,
    string? Decision,
    string? DecididoPor,
    string? MotivoDecision,
    string? FechaEvaluacion);

public sealed record Laboratorios(
    decimal? Tfg,
    decimal? CreatininaSerica,
    decimal? Alt,
    decimal? Ast,
    decimal? BilirrubinaTotal,
    string? ChildPugh);

public sealed record SugerenciaAjuste(
    string ClaveMedicamento,
    string? NombreMedicamento,
    string Tipo,
    string? Recomendacion,
    decimal? DosisActualDiariaMg,
    decimal? DosisSugeridaDiariaMg,
    decimal? PorcentajeReduccion,
    bool Contraindicado);

// CDU-13
public sealed record AsientoLibro(
    string FolioAsiento,
    string? ClaveMedicamento,
    string NumeroLote,
    string? Almacen,
    string TipoRegistro,
    int Cantidad,
    int? SaldoAnterior,
    int SaldoResultante,
    string? FolioReceta,
    string? CedulaMedico,
    string? Responsable,
    string? FechaRegistro);

// CDU-14
public sealed record ReaccionAdversa(
    string FolioSram,
    string? PacienteUuid,
    string? ClaveMedicamento,
    string? NumeroLote,
    string? Gravedad,
    string? Causalidad,
    string Estado);

// CDU-15
public sealed record BloqueoLote(
    string FolioMovimiento,
    string ClaveMedicamento,
    string NumeroLote,
    string? EstadoAnterior,
    string Estado,
    int PiezasInmovilizadas,
    int PiezasReservadasAfectadas,
    IReadOnlyList<UbicacionLote>? Ubicaciones);

public sealed record UbicacionLote(string? Almacen, string? UbicacionFisica, int CantidadExistente, int CantidadReservada);

// CDU-17
public sealed record LecturaFrio(
    string Almacen,
    string? OrigenSensor,
    decimal? Temperatura,
    decimal? Humedad,
    string Estado,
    bool Alerta,
    decimal? RangoMinimo,
    decimal? RangoMaximo,
    string? FechaHora,
    string? Observaciones,
    IReadOnlyList<LoteEnRiesgo>? LotesEnRiesgo);

public sealed record LoteEnRiesgo(string ClaveMedicamento, string? NombreGenerico, string NumeroLote, string? UbicacionFisica, int CantidadExistente);

// CDU-18
public sealed record LecturaAmbiental(
    string Almacen,
    string? OrigenSensor,
    decimal? Temperatura,
    decimal? Humedad,
    decimal? Iluminacion,
    string Estado,
    IReadOnlyList<string>? Alertas,
    string? FechaHora,
    string? Observaciones);

public sealed record VerificacionFotoproteccion(
    string FolioVerificacion,
    string ClaveMedicamento,
    string NumeroLote,
    string? Almacen,
    string? UbicacionFisica,
    string Resultado,
    decimal? IluminacionLux,
    string? FechaVerificacion);

public sealed record Custodia(
    string Almacen,
    string? Responsable,
    string? Cargo,
    bool Activa,
    string? FechaInicio,
    string? FechaFin,
    string? ResponsableAnterior);

public sealed record Resguardo(
    string FolioResguardo,
    string ClaveMedicamento,
    string NumeroLote,
    string? Almacen,
    string? UbicacionAnterior,
    string? UbicacionFisica,
    string? TipoResguardo,
    string? Custodio,
    string? FechaAsignacion);

// CDU-20
public sealed record BajaTecnica(
    string FolioBaja,
    string ClaveMedicamento,
    string NumeroLote,
    string Motivo,
    int CantidadBaja,
    string? EstadoLote,
    string? FolioRequerimiento,
    string? Responsable,
    string? FechaBaja);

// CDU-21
public sealed record Requerimiento(
    string FolioRequerimiento,
    string Origen,
    string ModuloDestino,
    string Prioridad,
    string Estado,
    string? ClaveMedicamento,
    int? Cantidad,
    string? Motivo,
    string? Referencia,
    string? FolioExterno,
    string? FechaRegistro,
    string? FechaActualizacion,
    IReadOnlyList<HistorialRequerimiento>? Historial);

public sealed record HistorialRequerimiento(string Estado, string? Fecha, string? PersonalUuid, string? Observaciones);

// CDU-26
public sealed record RecepcionLotes(
    string FolioRecepcion,
    string? FolioSolicitud,
    string? FolioSalida,
    string Estado,
    string? FolioActaRechazo,
    string? AcuseAlmacen,
    string? FechaRecepcion,
    IReadOnlyList<PartidaRecibida>? Partidas);

public sealed record PartidaRecibida(string ClaveMedicamento, string NumeroLote, int Cantidad, string Estado, string? MotivoRechazo);
