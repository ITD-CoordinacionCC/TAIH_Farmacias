namespace Farmacia.Dispensacion.Application.Common.Interfaces;

/// <summary>
/// Aviso en tiempo real de un registro nuevo en inventario.bitacora_intermodular.
/// No lleva el detalle: puede traer datos clínicos y quien lo necesite lo consulta por GET con su propio rol.
/// </summary>
public sealed record EventoFarmacia(
    long BitacoraId,
    string TipoOperacion,
    string ModuloOrigen,
    string ModuloDestino,
    string? ReferenciaId,
    DateTimeOffset Fecha);

/// <summary>
/// Publica los eventos de la bitácora una vez que quedaron guardados en la base.
/// </summary>
public interface INotificadorEventos
{
    Task PublicarAsync(IReadOnlyList<EventoFarmacia> eventos, CancellationToken cancellationToken = default);
}
