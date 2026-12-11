using System.Net;
using System.Text;
using Farmacia.Dispensacion.Application;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmacia.Dispensacion.UnitTests;

public sealed class TokenServicioSeguridadTests
{
    private const string Paciente = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";

    private static ServiceProvider CrearContenedor(HospitalFalso hospital, string modoSeguridad = "Http", string secreto = "secreto-de-prueba")
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Modulos:Seguridad:Modo"] = modoSeguridad,
                ["Modulos:Seguridad:UrlBase"] = "http://seguridad:5089",
                ["Modulos:Expediente:Modo"] = "Http",
                ["Modulos:Almacen:Modo"] = "Http",
                ["CuentaServicio:ClientId"] = "far-backend",
                ["CuentaServicio:ClientSecret"] = secreto
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config, $"TokenSeg_{Guid.NewGuid():N}");
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => hospital));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task ConSeguridadActivada_LosClientesUsanSuTokenYLoReutilizan()
    {
        var hospital = new HospitalFalso();
        await using var provider = CrearContenedor(hospital);
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IExpedienteClient>().ObtenerLaboratoriosAsync(Paciente);
        await scope.ServiceProvider.GetRequiredService<IAlmacenClient>().ConsultarSeguimientoAsync("SOL1");

        var pedido = Assert.Single(hospital.PedidosDeToken);
        Assert.Equal("http://seguridad:5089/connect/token", pedido.Url);
        Assert.Equal("grant_type=client_credentials&client_id=far-backend&client_secret=secreto-de-prueba", pedido.Cuerpo);
        Assert.Equal(["token-1", "token-1"], hospital.TokensRecibidos);
    }

    [Fact]
    public async Task SiElModuloRechazaElToken_PideUnoNuevoYReintentaUnaVez()
    {
        var hospital = new HospitalFalso { RechazosDelModulo = 1 };
        await using var provider = CrearContenedor(hospital);
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IExpedienteClient>().ObtenerLaboratoriosAsync(Paciente);

        Assert.Equal(["token-1", "token-2"], hospital.TokensRecibidos);
    }

    [Theory]
    [InlineData("Simulado", "secreto-de-prueba", 0)] // Seguridad sin activar
    [InlineData("Http", "", 0)]                      // todavía sin credenciales
    [InlineData("Http", "secreto-malo", 1)]          // Seguridad rechaza las credenciales
    public async Task SinTokenDeSeguridad_SeFirmaElPropioComoAntes(string modo, string secreto, int pedidosEsperados)
    {
        var hospital = new HospitalFalso();
        await using var provider = CrearContenedor(hospital, modo, secreto);
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IExpedienteClient>().ObtenerLaboratoriosAsync(Paciente);

        Assert.Equal(pedidosEsperados, hospital.PedidosDeToken.Count);
        var token = Assert.Single(hospital.TokensRecibidos);
        Assert.Equal(3, token.Split('.').Length); // JWT firmado por Farmacia
        Assert.NotNull(provider.GetRequiredService<ProveedorTokenSeguridad>());
    }

    /// <summary>Responde como Seguridad en /connect/token y como cualquier otro módulo en el resto de las rutas.</summary>
    private sealed class HospitalFalso : HttpMessageHandler
    {
        public List<(string Url, string Cuerpo)> PedidosDeToken { get; } = [];
        public List<string> TokensRecibidos { get; } = [];
        public int RechazosDelModulo { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/connect/token")
            {
                var cuerpo = await request.Content!.ReadAsStringAsync(cancellationToken);
                PedidosDeToken.Add((request.RequestUri.ToString(), cuerpo));
                return cuerpo.Contains("secreto-malo")
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : Json($$"""{ "access_token": "token-{{PedidosDeToken.Count}}", "token_type": "Bearer", "expires_in": 3600 }""");
            }

            TokensRecibidos.Add(request.Headers.Authorization!.Parameter!);
            if (RechazosDelModulo > 0)
            {
                RechazosDelModulo--;
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            return Json("{}");
        }

        private static HttpResponseMessage Json(string cuerpo) =>
            new(HttpStatusCode.OK) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
    }
}
