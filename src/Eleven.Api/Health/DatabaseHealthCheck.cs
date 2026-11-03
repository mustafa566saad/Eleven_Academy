using Microsoft.Extensions.Diagnostics.HealthChecks;
using Eleven.Infrastructure.Persistence;

namespace Eleven.Api.Health;

public class DatabaseHealthCheck : IHealthCheck
{
    private readonly ElevenDbContext _dbContext;

    public DatabaseHealthCheck(ElevenDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Database is connected.")
                : HealthCheckResult.Degraded("Database connection failed.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded($"Database check failed: {ex.Message}");
        }
    }
}

