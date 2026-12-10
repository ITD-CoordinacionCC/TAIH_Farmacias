using MediatR;

namespace Farmacia.Dispensacion.Application.Common.Interfaces;

/// <summary>
/// Contrato marcador para operaciones de escritura (siempre usan IWriteDbContext en BD Primaria).
/// </summary>
public interface ICommand<out TResponse> : IRequest<TResponse>
{
}

/// <summary>
/// Contrato marcador para operaciones de lectura (siempre usan IReadDbContext en Réplica Read-Only).
/// </summary>
public interface IQuery<out TResponse> : IRequest<TResponse>
{
}
