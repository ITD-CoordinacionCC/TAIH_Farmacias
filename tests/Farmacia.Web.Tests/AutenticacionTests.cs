using System.Net;
using Farmacia.Web.Tests.Infraestructura;

namespace Farmacia.Web.Tests;

public sealed class AutenticacionTests
{
    [Fact]
    public async Task LoginCorrecto_AbreSesionConElTokenDeLaApiYElRolDelUsuario()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();

        var respuesta = await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/", respuesta.Headers.Location?.OriginalString);

        var pedido = Assert.Single(fabrica.Api.A(HttpMethod.Post, "/api/auth/token"));
        Assert.Contains("client_id=farmacia", pedido.Cuerpo);
        Assert.Contains("rol=FAR_FARMACEUTICO", pedido.Cuerpo);
        Assert.Contains("personal_uuid=afcfc87c-6389-4d72-8916-a13ec498d5b3", pedido.Cuerpo);

        var inicio = await cliente.GetStringAsync("/");
        Assert.Contains("Farmacéutico (prueba)", System.Net.WebUtility.HtmlDecode(inicio));
    }

    [Fact]
    public async Task LoginConContrasenaIncorrecta_NoPideTokenYMuestraElError()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();

        var respuesta = await FabricaWeb.IniciarSesionAsync(cliente, "farmaceutico", "incorrecta");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("no son válidos", WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
        Assert.Empty(fabrica.Api.A(HttpMethod.Post, "/api/auth/token"));
    }

    [Fact]
    public async Task LoginDeUsuarioInexistente_MuestraElMismoError()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();

        var respuesta = await FabricaWeb.IniciarSesionAsync(cliente, "nadie");

        Assert.Contains("no son válidos", WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task LoginConLaApiCaida_AvisaQueLaApiNoResponde()
    {
        using var fabrica = new FabricaWeb();
        fabrica.Api.Fallar(HttpMethod.Post, "/api/auth/token");
        var cliente = fabrica.NuevoCliente();

        var respuesta = await FabricaWeb.IniciarSesionAsync(cliente, "supervisor");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("la API de Farmacia no responde", WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task PaginaSinSesion_RedirigeAlLoginConLaPaginaDeRegreso()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();

        var respuesta = await cliente.GetAsync("/Inventario/Caducidades");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.StartsWith("http://localhost/Login?ReturnUrl=%2FInventario%2FCaducidades", respuesta.Headers.Location?.ToString());
    }

    [Fact]
    public async Task CerrarSesion_BorraLaCookie()
    {
        using var fabrica = new FabricaWeb();
        var cliente = fabrica.NuevoCliente();
        await FabricaWeb.IniciarSesionAsync(cliente, "auxiliar");

        // El botón "Salir" está en el menú de cualquier página y manda al handler Salir del login.
        var token = await FabricaWeb.TokenAntifalsificacionAsync(cliente, "/");
        var respuesta = await cliente.PostAsync("/Login?handler=Salir",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);

        var despues = await cliente.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, despues.StatusCode);
        Assert.Contains("/Login", despues.Headers.Location?.ToString());
    }
}
