using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Enums;
using MediatR;

namespace Farmacia.Dispensacion.Application.Features.Derechos.Commands.ValidarDerecho;

public sealed class ValidarDerechoHandler : IRequestHandler<ValidarDerechoCommand, ValidarDerechoResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly ITrabajoSocialClient _trabajoSocialClient;

    public ValidarDerechoHandler(IWriteDbContext writeDb, ITrabajoSocialClient trabajoSocialClient)
    {
        _writeDb = writeDb;
        _trabajoSocialClient = trabajoSocialClient;
    }

    public async Task<ValidarDerechoResponse> Handle(
        ValidarDerechoCommand request,
        CancellationToken cancellationToken)
    {
        var externa = await _trabajoSocialClient.ValidarDerechosAsync(
            request.NumeroCedulaTrabajoSocial,
            request.NssCurp,
            request.PacienteUuid,
            cancellationToken);

        var resultado = !externa.ModuloDisponible
            ? ResultadoDerecho.Pendiente
            : externa.Vigente
                ? ResultadoDerecho.Autorizado
                : ResultadoDerecho.Rechazado;

        var ahora = DateTimeOffset.UtcNow;
        var registro = new ValidacionDerecho
        {
            PacienteReferencia = request.PacienteUuid,
            NssCurp = string.IsNullOrWhiteSpace(request.NssCurp) ? "NO_PROPORCIONADO" : request.NssCurp.Trim(),
            CedulaTrabajoSocial = string.IsNullOrWhiteSpace(request.NumeroCedulaTrabajoSocial)
                ? null
                : request.NumeroCedulaTrabajoSocial.Trim(),
            DerechoVigente = externa.Vigente,
            Resultado = resultado,
            Observaciones = externa.Observaciones,
            FechaValidacion = ahora,
            UsuarioReferencia = request.UsuarioReferencia?.Trim()
        };

        _writeDb.ValidacionesDerecho.Add(registro);
        await _writeDb.SaveChangesAsync(cancellationToken);

        return new ValidarDerechoResponse(
            PacienteUuid: request.PacienteUuid,
            NumeroCedula: registro.CedulaTrabajoSocial,
            NssCurp: string.IsNullOrWhiteSpace(request.NssCurp) ? null : request.NssCurp.Trim(),
            Vigente: externa.Vigente,
            Resultado: resultado,
            TipoCobertura: externa.TipoCobertura,
            FechaVencimiento: externa.FechaVencimiento?.ToString("yyyy-MM-ddTHH:mm:ss"),
            FechaValidacion: ahora.ToLocalTime().ToString("yyyy-MM-ddTHH:mm:ss"));
    }
}
