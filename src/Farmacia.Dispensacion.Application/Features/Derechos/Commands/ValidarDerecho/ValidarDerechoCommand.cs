using Farmacia.Dispensacion.Application.Common.Interfaces;

namespace Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;

/// <summary>
/// Command para validar vigencia de derechos mediante cédula de Trabajo Social o NSS/CURP (CDU-01).
/// </summary>
public sealed record ValidarDerechoCommand(
    string PacienteUuid,
    string? NumeroCedulaTrabajoSocial,
    string? NssCurp,
    string? UsuarioReferencia = null) : ICommand<ValidarDerechoResponse>;

public sealed record ValidarDerechoResponse(
    string PacienteUuid,
    string? NumeroCedula,
    string? NssCurp,
    bool Vigente,
    string Resultado,
    string TipoCobertura,
    string? FechaVencimiento,
    string FechaValidacion);
