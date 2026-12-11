namespace Farmacia.Web.Modelos;

// Respuestas de la API para catálogo, reglas clínicas, alternativas, envíos, auditoría, traspasos y despachos
// especializados (contenido de data.attributes).

// CDU-16 (FAR-2)
public sealed record Existencia(string ClaveMedicamento, bool Disponible, int CantidadDisponible, IReadOnlyList<AlternativaStock>? Alternativas);

public sealed record AlternativaStock(string ClaveMedicamento, string? NombreGenerico, int CantidadDisponible);

// CDU-28
public sealed record MedicamentoAdministracion(
    long Id,
    string ClaveInstitucional,
    string DenominacionGenerica,
    string Concentracion,
    string Presentacion,
    IReadOnlyList<string>? ViasAdministracion,
    string? GrupoTerapeutico,
    string? FraccionControlada,
    bool RequiereRedFria,
    bool AltoRiesgo,
    bool Activo);

public sealed record CambioCatalogo(string ClaveMedicamento, string Tipo, string? Fecha, string? Detalle);

// CDU-30
public sealed record ReglaInteraccion(
    long Id,
    string ClaveMedicamentoA,
    string? NombreMedicamentoA,
    string ClaveMedicamentoB,
    string? NombreMedicamentoB,
    string Severidad,
    string Descripcion,
    string? Recomendacion,
    bool Activa);

public sealed record ReglaDosis(long Id, string ClaveMedicamento, string GrupoEtario, decimal DosisMaxima, string UnidadMedida, string? PeriodoReferencia, bool Activa);

public sealed record AlertaLasaRegla(long Id, string ClaveA, string ClaveB, string TipoSimilitud, string Descripcion, string? MedidaPrevencion, bool Activa);

// CDU-25
public sealed record AlternativaDisponible(
    string ClaveMedicamento,
    string? Nombre,
    string? Concentracion,
    int CantidadDisponible,
    string? Justificacion,
    bool RequiereAutorizacionMedica);

public sealed record AlternativaCatalogo(long Id, string ClaveOrigen, string ClaveAlternativa, string Justificacion, bool RequiereAutorizacionMedica, bool Activa);

public sealed record PropuestaAlternativa(
    string FolioPropuesta,
    string FolioReceta,
    string ClaveOrigen,
    string ClaveAlternativa,
    string Estado,
    string? SolicitadoPor,
    string? Fecha);

// CDU-22
public sealed record EnvioIntermodular(
    string Folio,
    string ModuloDestino,
    string TipoEnvio,
    string Estado,
    bool Acuse,
    string? AcusePor,
    string? FechaAcuse,
    IReadOnlyList<EventoEnvio>? Historial);

public sealed record EventoEnvio(string Tipo, string? Estado, string? Usuario, string? Fecha, string? Observaciones);

// CDU-24
public sealed record SeguimientoResurtido(
    string FolioRequerimiento,
    string? FolioAlmacen,
    string EstadoAlmacen,
    IReadOnlyList<string>? FoliosSalida,
    bool RecepcionFisicaConfirmada,
    int CantidadDisponible,
    IReadOnlyList<ValePendiente>? ValesPendientes,
    bool ConsultaSimulada);

public sealed record ValePendiente(string FolioVale, int CantidadPendiente);

// CDU-29
public sealed record HojaAuditoria(string Folio, string Estado, IReadOnlyList<RenglonAuditoria> Renglones);

public sealed record RenglonAuditoria(
    long DetalleId,
    string ClaveMedicamento,
    string? Denominacion,
    string NumeroLote,
    string? FechaCaducidad,
    string? UbicacionFisica,
    int? CantidadFisica,
    int? Diferencia);

// CDU-31
public sealed record Transferencia(string Folio, int Cantidad, bool EsRepetida);

public sealed record ReposicionCarro(string FolioConsumo, string FolioReposicion, string Estado, bool EsRepetida);

public sealed record AlertaCaducidadSubalmacen(
    string Almacen,
    string ClaveMedicamento,
    string? NombreMedicamento,
    string NumeroLote,
    string? FechaCaducidad,
    int Cantidad,
    int DiasRestantes,
    string Estado);

// CDU-27 (FAR-9)
public sealed record DespachoEspecializado(
    string FolioDespacho,
    string? ModuloOrigen,
    string? FolioReferencia,
    string? TipoInsumo,
    string Estado,
    string? NumeroLote,
    string? FechaCaducidad);
