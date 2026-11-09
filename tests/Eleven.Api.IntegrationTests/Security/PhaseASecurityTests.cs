using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using FluentAssertions;

namespace Eleven.Api.IntegrationTests.Security;

/// <summary>
/// Phase A security tests: secrets and configuration validation.
/// These use a custom factory per test so each test can inject its own config.
/// </summary>
public class PhaseASecurityTests
{
    // ------------------------------------------------------------------ S01
    [Fact]
    public void Startup_ThrowsInvalidOperationException_WhenJwtKeyIsMissing()
    {
        var act = () => BuildFactory(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "",
            ["SuperAdmin:Email"] = "admin@example.com",
            ["SuperAdmin:Password"] = "TestAdmin123!",
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
        });

        act.Should().Throw<Exception>()
            .WithMessage("*Jwt:Key*");
    }

    [Fact]
    public void Startup_ThrowsInvalidOperationException_WhenJwtKeyIsShort()
    {
        var act = () => BuildFactory(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "tooshort",          // < 32 bytes
            ["SuperAdmin:Email"] = "admin@example.com",
            ["SuperAdmin:Password"] = "TestAdmin123!",
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
        });

        act.Should().Throw<Exception>()
            .WithMessage("*Jwt:Key*");
    }

    // ------------------------------------------------------------------ S24
    [Fact]
    public async Task DbSeeder_ThrowsInvalidOperationException_WhenSuperAdminEmailMissing()
    {
        // The seeder runs at app start. Build factory with no SuperAdmin:Email.
        var act = async () =>
        {
            using var factory = BuildFactory(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
                ["SuperAdmin:Email"] = "",     // missing
                ["SuperAdmin:Password"] = "TestAdmin123!",
                ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
            });
            // Force the host to start (and therefore seed) by making a request
            _ = await factory.CreateClient().GetAsync("/health");
        };

        await act.Should().ThrowAsync<Exception>()
            .WithMessage("*SuperAdmin:Email*");
    }

    [Fact]
    public async Task DbSeeder_ThrowsInvalidOperationException_WhenSuperAdminPasswordMissing()
    {
        var act = async () =>
        {
            using var factory = BuildFactory(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
                ["SuperAdmin:Email"] = "admin@example.com",
                ["SuperAdmin:Password"] = "",  // missing
                ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
            });
            _ = await factory.CreateClient().GetAsync("/health");
        };

        await act.Should().ThrowAsync<Exception>()
            .WithMessage("*SuperAdmin:Password*");
    }

    // ------------------------------------------------------------------ S23
    [Fact]
    public void Startup_ThrowsInvalidOperationException_WhenCorsOriginsEmpty()
    {
        var act = () => BuildFactory(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
            ["SuperAdmin:Email"] = "admin@example.com",
            ["SuperAdmin:Password"] = "TestAdmin123!",
            ["Cors:AllowedOrigins:0"] = "",
        });

        act.Should().Throw<Exception>()
            .WithMessage("*Cors:AllowedOrigins*");
    }

    [Fact]
    public void Startup_ThrowsInvalidOperationException_WhenCorsOriginIsWildcard()
    {
        var act = () => BuildFactory(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
            ["SuperAdmin:Email"] = "admin@example.com",
            ["SuperAdmin:Password"] = "TestAdmin123!",
            ["Cors:AllowedOrigins:0"] = "*",
        });

        act.Should().Throw<Exception>()
            .WithMessage("*Cors:AllowedOrigins*");
    }

    [Fact]
    public void Startup_ThrowsInvalidOperationException_WhenCorsOriginIsBlank()
    {
        var act = () => BuildFactory(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
            ["SuperAdmin:Email"] = "admin@example.com",
            ["SuperAdmin:Password"] = "TestAdmin123!",
            ["Cors:AllowedOrigins:0"] = "   ",  // blank
        });

        act.Should().Throw<Exception>()
            .WithMessage("*Cors:AllowedOrigins*");
    }

    // ------------------------------------------------------------------ helpers
    private static WebApplicationFactory<Program> BuildFactory(Dictionary<string, string?> overrides)
    {
        var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");

                foreach (var (k, v) in overrides)
                {
                    builder.UseSetting(k, v);
                }

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(overrides);
                });

                builder.ConfigureServices(services =>
                {
                    services.PostConfigure<HealthCheckServiceOptions>(options =>
                    {
                        var dbCheck = options.Registrations.FirstOrDefault(x => x.Name == "database");
                        if (dbCheck is not null) options.Registrations.Remove(dbCheck);
                        options.Registrations.Add(new HealthCheckRegistration(
                            "database",
                            _ => new MockHealthyDbCheck(),
                            HealthStatus.Degraded,
                            ["readiness"]));
                    });
                });
            });

        // Trigger host initialization — throws if startup validation fails
        try { _ = factory.Services; }
        catch { factory.Dispose(); throw; }

        return factory;
    }

    private sealed class MockHealthyDbCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(HealthCheckResult.Healthy("ok"));
    }
}
