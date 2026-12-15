using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Eleven.Api.IntegrationTests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    // One disposable SQL Server per test process. Never inherit a developer connection.
    private static readonly Lazy<Task<string>> Database = new(async () =>
    {
        var sql = new Testcontainers.MsSql.MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
        await sql.StartAsync();
        return new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql.GetConnectionString())
        {
            InitialCatalog = $"ElevenTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = true
        }.ConnectionString;
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", Database.Value.GetAwaiter().GetResult());
        builder.UseSetting("Admissions:WorkerEnabled", "false");

        builder.UseSetting("Jwt:Key", "TestOnly_JwtKey_32BytesMinimum_!!");
        builder.UseSetting("Jwt:Issuer", "ElevenAcademy");
        builder.UseSetting("Jwt:Audience", "ElevenAcademyClient");
        builder.UseSetting("SuperAdmin:Email", "testadmin@example.com");
        builder.UseSetting("SuperAdmin:Password", "TestAdmin123!");
        builder.UseSetting("SuperAdmin:FirstName", "Test");
        builder.UseSetting("SuperAdmin:LastName", "Admin");
        builder.UseSetting("SuperAdmin:Phone", "+10000000000");
        builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:4200");
        builder.UseSetting("Overdue:Enabled", "false");
        builder.UseSetting("Academy:TimeZone", "Africa/Cairo");
        builder.UseSetting("Access:GraceDaysCacheSeconds", "0");
        builder.UseSetting("Notifications:InstallmentJobEnabled", "false");
        builder.UseSetting("Smtp:Enabled", "false");

        // Inject required configuration values so the app can start in tests
        // without real user-secrets or environment variables.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // S01: Jwt:Key must be >= 32 UTF-8 bytes
                ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
                ["Jwt:Issuer"] = "ElevenAcademy",
                ["Jwt:Audience"] = "ElevenAcademyClient",

                // S24: SuperAdmin credentials required by DbSeeder
                ["SuperAdmin:Email"] = "testadmin@example.com",
                ["SuperAdmin:Password"] = "TestAdmin123!",
                ["SuperAdmin:FirstName"] = "Test",
                ["SuperAdmin:LastName"] = "Admin",
                ["SuperAdmin:Phone"] = "+10000000000",

                // S23: CORS must have at least one valid (non-wildcard) origin
                ["Cors:AllowedOrigins:0"] = "http://localhost:4200",

                // M5: Academy TimeZone, Overdue background processing flag, and access grace days cache
                ["Overdue:Enabled"] = "false",
                ["Academy:TimeZone"] = "Africa/Cairo",
                ["Access:GraceDaysCacheSeconds"] = "0",
                ["Notifications:InstallmentJobEnabled"] = "false",
                ["Smtp:Enabled"] = "false",
            });
        });

        builder.ConfigureServices(services =>
        {
            // Replace IDateTimeProvider with FakeDateTimeProvider for deterministic testing
            var dateTimeDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IDateTimeProvider));
            if (dateTimeDescriptor is not null)
            {
                services.Remove(dateTimeDescriptor);
            }
            services.AddSingleton<FakeDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(sp => sp.GetRequiredService<FakeDateTimeProvider>());

            var emailDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IEmailService));
            if (emailDescriptor is not null)
            {
                services.Remove(emailDescriptor);
            }
            services.AddSingleton<FakeEmailService>();
            services.AddSingleton<IEmailService>(sp => sp.GetRequiredService<FakeEmailService>());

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
