using Farmacia.Web.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Farmacia.Web.TiempoReal;

/// <summary>
/// Canal en vivo entre la Web y el navegador (misma cookie de sesión que las páginas). Cada conexión entra al grupo de
/// su rol, para que solo reciba los avisos de las pantallas que puede abrir. El navegador escucha <see cref="Mensaje"/>.
/// </summary>
[Authorize]
public sealed class NotificacionesHub : Hub
{
    public const string Ruta = "/hubs/notificaciones";
    public const string Mensaje = "aviso";

    public static string Grupo(string rol) => $"rol:{rol}";

    public override async Task OnConnectedAsync()
    {
        var usuario = Context.User;
        if (usuario is not null)
        {
            foreach (var rol in RolesWeb.Todos.Split(','))
            {
                if (usuario.IsInRole(rol))
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, Grupo(rol));
                }
            }
        }

        await base.OnConnectedAsync();
    }
}
