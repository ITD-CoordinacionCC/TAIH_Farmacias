using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Farmacia.Dispensacion.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? inMemoryDbNameOverride = null)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<ModulosOptions>(configuration.GetSection(ModulosOptions.SectionName));
        services.Configure<CuentaServicioOptions>(configuration.GetSection(CuentaServicioOptions.SectionName));

        // Tiempo real: cada registro nuevo de la bitácora se publica al guardarse. El host (la API) reemplaza el
        // notificador nulo por el de SignalR.
        services.TryAddSingleton<INotificadorEventos, NotificadorEventosNulo>();
        services.AddScoped<PublicarBitacoraInterceptor>();

        var useInMemory = !string.IsNullOrWhiteSpace(inMemoryDbNameOverride)
                          || configuration.GetValue<bool>("UseInMemoryDatabase");

        if (useInMemory)
        {
            // El nombre se resuelve al crear el contexto con la configuración final del host, para que cada
            // WebApplicationFactory de las pruebas use su propia base en memoria aunque sobrescriba la configuración
            // después de que Program.cs registró los servicios.
            string ResolverNombreBase(IServiceProvider sp) =>
                inMemoryDbNameOverride
                ?? sp.GetService<IConfiguration>()?["InMemoryDatabaseName"]
                ?? configuration["InMemoryDatabaseName"]
                ?? "HospitalFarmaciaInMemory";

            services.AddDbContext<FarmaciaWriteDbContext>((sp, opt) => opt
                .UseInMemoryDatabase(ResolverNombreBase(sp))
                .AddInterceptors(sp.GetRequiredService<PublicarBitacoraInterceptor>()));
            services.AddDbContext<FarmaciaReadDbContext>((sp, opt) => opt.UseInMemoryDatabase(ResolverNombreBase(sp)));
        }
        else
        {
            var writeConn = configuration.GetConnectionString("WriteDatabase")
                            ?? throw new InvalidOperationException("Falta ConnectionStrings:WriteDatabase.");
            var readConn = configuration.GetConnectionString("ReadDatabase") ?? writeConn;

            services.AddDbContext<FarmaciaWriteDbContext>((sp, opt) => opt
                .UseNpgsql(writeConn)
                .AddInterceptors(sp.GetRequiredService<PublicarBitacoraInterceptor>()));
            services.AddDbContext<FarmaciaReadDbContext>(opt => opt.UseNpgsql(readConn));
        }

        services.AddScoped<IWriteDbContext>(sp => sp.GetRequiredService<FarmaciaWriteDbContext>());
        services.AddScoped<IReadDbContext>(sp => sp.GetRequiredService<FarmaciaReadDbContext>());

        services.AddSingleton<ITokenService, JwtTokenService>();

        var timeoutSeconds = Math.Clamp(configuration.GetValue<int?>("SegundosEspera") ?? 5, 1, 30);

        services.AddHttpClient(ProveedorTokenSeguridad.ClienteHttp, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });
        services.AddSingleton<ProveedorTokenSeguridad>();

        services.AddHttpClient<ITrabajoSocialClient, TrabajoSocialClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });

        services.AddHttpClient<IAlmacenClient, AlmacenClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });

        services.AddHttpClient<IExpedienteClient, ExpedienteClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });

        return services;
    }
}
