using Farmacia.Dispensacion.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Farmacia.Dispensacion.Api.Salud;

/// <summary>GET /salud: la API está arriba y alcanza la base de escritura (lo usa Docker para saber cuándo está lista).</summary>
public sealed class SaludBaseDatos(FarmaciaWriteDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("No hay conexión con la base de datos.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("No hay conexión con la base de datos.", ex);
        }
    }
}
