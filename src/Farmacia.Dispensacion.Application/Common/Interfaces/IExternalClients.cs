namespace Farmacia.Dispensacion.Application.Common.Interfaces;

public sealed record ValidacionDerechoExternaResult(
    bool Vigente,
    string TipoCobertura,
    string? PacienteUuid,
    bool ModuloDisponible,
    string? Observaciones,
    DateTime? FechaVencimiento = null);

public sealed record ResurtidoAlmacenResult(
    string? FolioRequisicion,
    string Estado,
    bool ModuloDisponible);

/// <summary>
/// Seguimiento de una requisición en Almacén (GET /api/solicitudes-insumos/{folio}/seguimiento).
/// </summary>
public sealed record SeguimientoSolicitudAlmacenResult(
    string Folio,
    string? Estado,
    IReadOnlyList<string> FoliosSalida,
    bool ModuloDisponible,
    bool Encontrada);

public sealed record PartidaComprobanteAlmacen(
    string PartidaSalidaId,
    string Clave,
    string? Lote,
    decimal Cantidad);

/// <summary>
/// Disponibilidad de la remisión de Almacén: DISPONIBLE (se cruza contra la recepción), NO_ENCONTRADO (Almacén la rechazó)
/// o NO_DISPONIBLE (Almacén caído o modo simulado: solo verificación física).
/// </summary>
public static class DisponibilidadRemision
{
    public const string Disponible = "DISPONIBLE";
    public const string NoEncontrado = "NO_ENCONTRADO";
    public const string NoDisponible = "NO_DISPONIBLE";
}

/// <summary>
/// Comprobante (remisión) de una salida de Almacén (GET /api/solicitudes-insumos/{folio}/comprobantes/{folioSalida}).
/// </summary>
public sealed record ComprobanteSalidaAlmacenResult(
    string FolioSolicitud,
    string FolioSalida,
    IReadOnlyList<PartidaComprobanteAlmacen> Partidas,
    string Disponibilidad);

public sealed record PartidaAcuseAlmacen(
    string PartidaSalidaId,
    decimal Aceptada,
    decimal Rechazada,
    string? Motivo);

/// <summary>
/// Resultado del acuse de recepción (POST /api/salidas/{folioSalida}/acuse). Estado: ENVIADO, PENDIENTE o RECHAZADO.
/// </summary>
public sealed record AcuseAlmacenResult(
    string Estado,
    bool ModuloDisponible);

public sealed record PersonalSaludResult(
    string PersonalUuid,
    string? CedulaProfesional,
    string? NombreCompleto,
    bool ModuloDisponible,
    bool Simulado = false);

/// <summary>
/// Cliente intermodular para Trabajo Social (Sección 7 de CONTRATO-HOSPITAL.md: Simulado o Http).
/// </summary>
public interface ITrabajoSocialClient
{
    Task<ValidacionDerechoExternaResult> ValidarDerechosAsync(
        string? numeroCedula,
        string? nssCurp,
        string? pacienteUuid = null,
        CancellationToken cancellationToken = default);

    Task<PersonalSaludResult> ObtenerPersonalPorUuidAsync(
        string personalUuid,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Cliente intermodular para Almacén General (Sección 7 de CONTRATO-HOSPITAL.md: Simulado o Http).
/// </summary>
public interface IAlmacenClient
{
    Task<ResurtidoAlmacenResult> SolicitarResurtidoAsync(
        string claveMedicamento,
        int cantidadSolicitada,
        string folioReferencia,
        string prioridad,
        CancellationToken cancellationToken = default);

    Task<SeguimientoSolicitudAlmacenResult> ConsultarSeguimientoAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default);

    Task<ComprobanteSalidaAlmacenResult> ObtenerComprobanteAsync(
        string folioSolicitud,
        string folioSalida,
        CancellationToken cancellationToken = default);

    Task<AcuseAlmacenResult> ConfirmarAcuseAsync(
        string folioSalida,
        IReadOnlyList<PartidaAcuseAlmacen> partidas,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Datos clínicos del paciente para ajuste posológico (EXP-1, propuesta de FAR): edad, peso y laboratorios renales y hepáticos.
/// </summary>
public sealed record LaboratoriosPacienteResult(
    bool ModuloDisponible,
    bool Encontrado,
    bool Simulado,
    int? Edad,
    decimal? PesoKg,
    decimal? Tfg,
    decimal? CreatininaSerica,
    decimal? Alt,
    decimal? Ast,
    decimal? BilirrubinaTotal,
    string? ChildPugh,
    string? FechaMuestra);

/// <summary>
/// Cliente intermodular para Expediente Clínico (sección 7 de CONTRATO-HOSPITAL.md: Simulado o Http).
/// </summary>
public interface IExpedienteClient
{
    Task<LaboratoriosPacienteResult> ObtenerLaboratoriosAsync(
        string pacienteUuid,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Servicio emisor de tokens JWT compatibles con Seguridad Informática (Sección 4 de CONTRATO-HOSPITAL.md).
/// </summary>
public interface ITokenService
{
    (string AccessToken, int ExpiresInSeconds) GenerarToken(
        string clientId,
        string modulo,
        string rol,
        string? personalUuid = null,
        IEnumerable<KeyValuePair<string, string>>? claimsAdicionales = null);
}
