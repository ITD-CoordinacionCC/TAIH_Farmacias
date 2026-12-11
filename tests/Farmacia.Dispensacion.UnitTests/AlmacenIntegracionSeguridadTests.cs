using System.Net;
using System.Text.Json;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class AlmacenIntegracionSeguridadTests
{
    [Fact]
    public async Task SolicitudAAlmacen_UsaTokenDeSeguridadYModuloOrigenConfigurado()
    {
        var tokenSeguridad = new StubTokenEndpointHandler();
        var almacen = new StubAlmacenHandler();
        var modulos = new ModulosOptions
        {
            Seguridad = new ModuloEndpointOptions { UrlBase = "http://seguridad.test", Modo = "Http" },
            Almacen = new ModuloEndpointOptions
            {
                UrlBase = "http://almacen.test",
                Modo = "Http",
                ModuloOrigen = "FARMACIA",
                AreaId = "00000000-0000-4000-8000-000000005109",
                SolicitanteUuid = "00000000-0000-4000-8000-000000005109",
                Permisos = ["almacen.solicitudes.crear"]
            }
        };
        var proveedor = new ProveedorTokenSeguridad(
            new StubHttpClientFactory(tokenSeguridad),
            Options.Create(modulos),
            Options.Create(new CuentaServicioOptions { ClientId = "far-backend", ClientSecret = "secreto-de-prueba" }),
            NullLogger<ProveedorTokenSeguridad>.Instance);
        var servicio = new AlmacenClient(
            new HttpClient(almacen),
            Options.Create(modulos),
            new TokenServiceQueFalla(),
            NullLogger<AlmacenClient>.Instance,
            proveedor);

        var resultado = await servicio.SolicitarResurtidoAsync(
            "010000010400", 4, "FAR-REQ-TEST-001", "NORMAL");

        Assert.True(resultado.ModuloDisponible);
        Assert.Equal("ALM-2026-0001", resultado.FolioRequisicion);
        Assert.Equal("Bearer token-seguridad-prueba", almacen.Autorizacion);
        Assert.Equal("FARMACIA", almacen.Cuerpo?.RootElement.GetProperty("moduloOrigen").GetString());
        Assert.Equal(1, tokenSeguridad.Solicitudes);
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubTokenEndpointHandler : HttpMessageHandler
    {
        public int Solicitudes { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Solicitudes++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"access_token":"token-seguridad-prueba","expires_in":3600,"token_type":"Bearer"}""")
            });
        }
    }

    private sealed class StubAlmacenHandler : HttpMessageHandler
    {
        public string? Autorizacion { get; private set; }
        public JsonDocument? Cuerpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal("/api/solicitudes-insumos", request.RequestUri?.AbsolutePath);
            Autorizacion = request.Headers.Authorization?.ToString();
            Cuerpo = await JsonDocument.ParseAsync(
                await request.Content!.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent(
                    """{"data":{"attributes":{"folio":"ALM-2026-0001"}}}""")
            };
        }
    }

    private sealed class TokenServiceQueFalla : Farmacia.Dispensacion.Application.Common.Interfaces.ITokenService
    {
        public (string AccessToken, int ExpiresInSeconds) GenerarToken(
            string clientId,
            string modulo,
            string rol,
            string? personalUuid = null,
            IEnumerable<KeyValuePair<string, string>>? claimsAdicionales = null) =>
            throw new InvalidOperationException("No debe firmarse un token local si Seguridad entregó uno válido.");
    }
}
