using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Eleven.Infrastructure.Persistence;

namespace Eleven.Api.Health;

public class DatabaseHealthCheck : IHealthCheck
{
    private readonly ElevenDbContext _dbContext;
    private readonly ILogger<DatabaseHealthCheck> _logger;

    public DatabaseHealthCheck(ElevenDbContext dbContext, ILogger<DatabaseHealthCheck> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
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
            _logger.LogWarning(ex, "Database readiness health check failed.");
            return HealthCheckResult.Degraded("Database connectivity check failed.");
        }
    }
}

