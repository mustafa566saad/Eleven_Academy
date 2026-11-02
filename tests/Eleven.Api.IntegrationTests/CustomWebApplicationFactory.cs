using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Eleven.Api.IntegrationTests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<HealthCheckServiceOptions>(options =>
            {
                var dbCheck = options.Registrations.FirstOrDefault(x => x.Name == "database");
                if (dbCheck is not null)
                {
                    options.Registrations.Remove(dbCheck);
                }

                options.Registrations.Add(new HealthCheckRegistration(
                    "database",
                    _ => new MockHealthyDbCheck(),
                    HealthStatus.Degraded,
                    ["readiness"]));
            });
        });
    }

    private sealed class MockHealthyDbCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(HealthCheckResult.Healthy("Database is connected (test)."));
        }
    }
}
