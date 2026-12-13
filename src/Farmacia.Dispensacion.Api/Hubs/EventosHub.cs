using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Farmacia.Dispensacion.Api.Hubs;

/// <summary>
/// Canal de solo lectura (WebSockets, con respaldo a SSE o long polling) por el que Farmacia avisa de cada registro
/// nuevo en la bitácora intermodular. Se conectan la Web de Farmacia y los módulos que tengan token del hospital.
/// El cliente escucha el mensaje <see cref="Mensaje"/>; no hay métodos que el cliente pueda invocar.
/// </summary>
[Authorize]
public sealed class EventosHub : Hub
{
    public const string Ruta = "/hubs/eventos";
    public const string Mensaje = "evento";
}
