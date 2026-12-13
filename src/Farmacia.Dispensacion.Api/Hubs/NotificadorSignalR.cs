using Farmacia.Dispensacion.Application.Common.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Farmacia.Dispensacion.Api.Hubs;

/// <summary>Envía los eventos de la bitácora a todos los clientes conectados al hub (todos están autenticados).</summary>
public sealed class NotificadorSignalR(IHubContext<EventosHub> hub) : INotificadorEventos
{
    public async Task PublicarAsync(IReadOnlyList<EventoFarmacia> eventos, CancellationToken cancellationToken = default)
    {
        foreach (var evento in eventos)
        {
            await hub.Clients.All.SendAsync(EventosHub.Mensaje, evento, cancellationToken);
        }
    }
}
