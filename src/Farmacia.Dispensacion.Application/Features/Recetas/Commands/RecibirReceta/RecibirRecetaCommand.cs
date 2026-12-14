using Farmacia.Dispensacion.Application.Common.Interfaces;

namespace Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;

public sealed record PartidaRecetaItem(
    string ClaveMedicamento,
    string Dosis,
    string ViaAdministracion,
    int? FrecuenciaHoras,
    int? DuracionDias,
    int CantidadSolicitada);

/// <summary>
/// Command para recibir, validar y alistar automáticamente (PEPS) una receta externa (FAR-3 / CDU-02, CDU-04, CDU-05).
/// </summary>
public sealed record RecibirRecetaCommand(
    string ModuloOrigen,
    string FolioReferencia,
    string PacienteUuid,
    string? MedicoPersonalUuid,
    string? CedulaMedico,
    string? CedulaTrabajoSocial,
    string? NssCurp,
    string TipoReceta,
    int? EntregasAutorizadas,
    bool? AlergiasValidadasExpediente,
    DateTime FechaEmision,
    IReadOnlyList<PartidaRecetaItem> Partidas,
    string? UsuarioReferencia = null,
    int IntervaloResurtidoDias = 30) : ICommand<RecibirRecetaResponse>;

public sealed record RecibirRecetaResponse(
    string FolioReceta,
    string Estado,
    IReadOnlyList<string> FoliosVales,
    IReadOnlyList<string> ObservacionesClinicas,
    string? MotivoRechazo,
    bool EsRepetida);
