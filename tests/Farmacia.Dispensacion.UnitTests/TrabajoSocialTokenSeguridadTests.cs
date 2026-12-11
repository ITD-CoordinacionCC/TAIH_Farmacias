using System.Net;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class TrabajoSocialTokenSeguridadTests
{
    [Fact]
    public async Task ConsultasDeTrabajoSocial_UsanTokenDeSeguridadEnAmbasRutas()
    {
        var seguridad = new StubTokenEndpointHandler();
        var trabajoSocial = new StubTrabajoSocialHandler();
        var modulos = new ModulosOptions
        {
            Seguridad = new ModuloEndpointOptions { UrlBase = "http://seguridad.test", Modo = "Http" },
            TrabajoSocial = new ModuloEndpointOptions { UrlBase = "http://trabajo-social.test", Modo = "Http" }
        };
        var cuenta = new CuentaServicioOptions { ClientId = "far-backend", ClientSecret = "secreto-de-prueba" };
        var proveedor = new ProveedorTokenSeguridad(
            new StubHttpClientFactory(seguridad),
            Options.Create(modulos),
            Options.Create(cuenta),
            NullLogger<ProveedorTokenSeguridad>.Instance);
        var tokenLocal = new TokenServiceQueFalla();
        var cliente = new TrabajoSocialClient(
            new HttpClient(trabajoSocial),
            Options.Create(modulos),
            tokenLocal,
            NullLogger<TrabajoSocialClient>.Instance,
            proveedor);

        var derecho = await cliente.ValidarDerechosAsync(null, null, "paciente-prueba");
        var personal = await cliente.ObtenerPersonalPorUuidAsync("medico-prueba");

        Assert.True(derecho.ModuloDisponible);
        Assert.True(derecho.Vigente);
        Assert.True(personal.ModuloDisponible);
        Assert.Equal("1234567", personal.CedulaProfesional);
        Assert.Equal(1, seguridad.Solicitudes);
        Assert.Equal(2, trabajoSocial.Solicitudes.Count);
        Assert.All(trabajoSocial.Solicitudes, solicitud =>
            Assert.Equal("Bearer token-seguridad-prueba", solicitud.Autorizacion));
        Assert.Equal(0, tokenLocal.Solicitudes);
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubTokenEndpointHandler : HttpMessageHandler
    {
        public int Solicitudes { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Solicitudes++;
            Assert.Equal("/connect/token", request.RequestUri?.AbsolutePath);
            var formulario = await request.Content!.ReadAsStringAsync(cancellationToken);
            Assert.Contains("grant_type=client_credentials", formulario);
            Assert.Contains("client_id=far-backend", formulario);
            Assert.Contains("client_secret=secreto-de-prueba", formulario);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"access_token":"token-seguridad-prueba","expires_in":3600,"token_type":"Bearer"}""")
            };
        }
    }

    private sealed class StubTrabajoSocialHandler : HttpMessageHandler
    {
        public List<(string Ruta, string? Autorizacion)> Solicitudes { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Solicitudes.Add((request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString()));
            var contenido = request.RequestUri.AbsolutePath.Contains("/derechohabiencia", StringComparison.Ordinal)
                ? """{"data":{"attributes":{"pacienteId":"paciente-prueba","institucion":"IMSS","vigente":true}}}"""
                : """{"data":{"attributes":{"personalUuid":"medico-prueba","cedulaProfesional":"1234567","nombreCompleto":"Médico de prueba"}}}""";

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(contenido)
            });
        }
    }

    private sealed class TokenServiceQueFalla : ITokenService
    {
        public int Solicitudes { get; private set; }

        public (string AccessToken, int ExpiresInSeconds) GenerarToken(
            string clientId,
            string modulo,
            string rol,
            string? personalUuid = null,
            IEnumerable<KeyValuePair<string, string>>? claimsAdicionales = null)
        {
            Solicitudes++;
            throw new InvalidOperationException("No debe firmarse un token local si Seguridad entregó uno válido.");
        }
    }
}
