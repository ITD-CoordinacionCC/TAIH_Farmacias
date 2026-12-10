using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Infrastructure.ExternalClients;
using Farmacia.Dispensacion.Infrastructure.Persistence;
using Farmacia.Dispensacion.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        var useInMemory = !string.IsNullOrWhiteSpace(inMemoryDbNameOverride)
                          || configuration.GetValue<bool>("UseInMemoryDatabase");

        if (useInMemory)
        {
            var dbName = inMemoryDbNameOverride
                         ?? configuration["InMemoryDatabaseName"]
                         ?? "HospitalFarmaciaInMemory";

            services.AddDbContext<FarmaciaWriteDbContext>(opt => opt.UseInMemoryDatabase(dbName));
            services.AddDbContext<FarmaciaReadDbContext>(opt => opt.UseInMemoryDatabase(dbName));
        }
        else
        {
            var writeConn = configuration.GetConnectionString("WriteDatabase")
                            ?? throw new InvalidOperationException("Falta ConnectionStrings:WriteDatabase.");
            var readConn = configuration.GetConnectionString("ReadDatabase") ?? writeConn;

            services.AddDbContext<FarmaciaWriteDbContext>(opt => opt.UseNpgsql(writeConn));
            services.AddDbContext<FarmaciaReadDbContext>(opt => opt.UseNpgsql(readConn));
        }

        services.AddScoped<IWriteDbContext>(sp => sp.GetRequiredService<FarmaciaWriteDbContext>());
        services.AddScoped<IReadDbContext>(sp => sp.GetRequiredService<FarmaciaReadDbContext>());

        services.AddSingleton<ITokenService, JwtTokenService>();

        var timeoutSeconds = Math.Clamp(configuration.GetValue<int?>("SegundosEspera") ?? 5, 1, 30);

        services.AddHttpClient<ITrabajoSocialClient, TrabajoSocialClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });

        services.AddHttpClient<IAlmacenClient, AlmacenClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });

        return services;
    }
}
