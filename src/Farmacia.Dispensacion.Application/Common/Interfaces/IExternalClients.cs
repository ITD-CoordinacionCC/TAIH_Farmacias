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

public sealed record PersonalSaludResult(
    string PersonalUuid,
    string? CedulaProfesional,
    string? NombreCompleto,
    bool ModuloDisponible);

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
        string? personalUuid = null);
}
