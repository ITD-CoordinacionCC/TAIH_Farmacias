using System.Net;
using System.Reflection;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Web.Navegacion;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Tests.Infraestructura;
using Farmacia.Web.TiempoReal;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Web.Tests;

public sealed class TiempoRealTests
{
    private static EventoApi Evento(string tipo) =>
        new(1, tipo, "FAR", "CE", "REF-1", DateTimeOffset.UtcNow);

    [Fact]
    public void ValesDisponibles_AvisaEnVentanillaSoloALosRolesQuePuedenCanjear()
    {
        var (aviso, roles) = DestinatariosEvento.Resolver(Evento(TipoOperacionBitacora.ValesDisponiblesCanje));

        Assert.Equal("/Dispensacion/Vales", aviso.Pagina);
        Assert.Equal("REF-1", aviso.ReferenciaId);
        Assert.Contains(RolesFarmacia.Auxiliar, roles);
        Assert.DoesNotContain(RolesFarmacia.ResponsableSanitario, roles);
    }

    [Fact]
    public void TodosLosTiposDeBitacora_TienenAvisoPropioYLlevanAUnaPantallaDelMenu()
    {
        var tipos = typeof(TipoOperacionBitacora)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!);

        foreach (var tipo in tipos)
        {
            var (aviso, roles) = DestinatariosEvento.Resolver(Evento(tipo));
            Assert.DoesNotContain("Nuevo evento en la bitácora", aviso.Texto);
            var opcion = Assert.Single(Menu.Opciones, o => o.Pagina == aviso.Pagina);
            Assert.Equal(opcion.Roles.Split(','), roles);
        }
    }

    [Fact]
    public void TipoDesconocido_CaeEnLaBitacoraDeEnvios()
    {
        var (aviso, _) = DestinatariosEvento.Resolver(Evento("TIPO_NUEVO"));

        Assert.Equal("/Abasto/BitacoraEnvios", aviso.Pagina);
        Assert.Contains("TIPO_NUEVO", aviso.Texto);
    }

    [Fact]
    public async Task HubDelNavegador_SinSesion_Rechaza401()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();

        var respuesta = await cliente.PostAsync("/hubs/notificaciones/negotiate?negotiateVersion=1", null);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task HubDelNavegador_ConSesion_NegociaLaConexionYElLayoutCargaElScript()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        var respuesta = await cliente.PostAsync("/hubs/notificaciones/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        var inicio = await cliente.GetStringAsync("/");
        Assert.Contains("id=\"avisos-en-vivo\"", inicio);
        Assert.Contains("/lib/microsoft-signalr/signalr.min.", inicio);
        Assert.Contains("/js/notificaciones.", inicio); // con huella de versión: notificaciones.<hash>.js
    }

    [Fact]
    public async Task TokenDeServicio_SePideSinRolNiPersona()
    {
        using var fabrica = new FabricaWeb();
        using var scope = fabrica.Services.CreateScope();
        var autenticacion = scope.ServiceProvider.GetRequiredService<AutenticacionService>();

        var token = await autenticacion.PedirTokenServicioAsync(CancellationToken.None);

        Assert.Equal(ApiFalsa.TokenDePrueba, token?.AccessToken);
        var pedido = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/auth/token"));
        Assert.Contains("client_id=farmacia", pedido.Cuerpo);
        Assert.DoesNotContain("rol=", pedido.Cuerpo);
        Assert.DoesNotContain("personal_uuid=", pedido.Cuerpo);
    }
}
