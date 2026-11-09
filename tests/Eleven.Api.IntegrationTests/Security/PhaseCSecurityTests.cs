using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace Eleven.Api.IntegrationTests.Security;

public class PhaseCSecurityTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task S22_SecurityHeaders_ArePresent_OnResponses()
    {
        var response = await _client.GetAsync("/health");

        response.Headers.GetValues("X-Frame-Options").Should().Contain("DENY");
        response.Headers.GetValues("Referrer-Policy").Should().Contain("no-referrer");
        response.Headers.GetValues("Permissions-Policy").Should().Contain("camera=(), microphone=(), geolocation=()");
    }

    [Fact]
    public async Task S22_Hsts_IsAbsent_InDevelopment()
    {
        var response = await _client.GetAsync("/health");

        // HSTS header must NOT be emitted in Development environment
        response.Headers.Contains("Strict-Transport-Security").Should().BeFalse();
    }

    [Fact]
    public async Task S20_AuthRateLimiter_SixthRequest_Returns429TooManyRequests()
    {
        // Each factory has its own isolated rate limiter state
        using var isolatedFactory = CreateIsolatedRateLimitFactory();
        var client = isolatedFactory.CreateClient();

        // 5 requests within the window should not be rate-limited (they return 400 Bad Request)
        for (var i = 0; i < 5; i++)
        {
            var res = await client.PostAsJsonAsync("/api/v1/auth/login", new { Email = "", Password = "" });
            res.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"attempt {i + 1} should be 400");
        }

        // The 6th request within the 1-minute window must be rejected with 429
        var sixth = await client.PostAsJsonAsync("/api/v1/auth/login", new { Email = "", Password = "" });
        sixth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task S20_UnknownProxy_WithSpoofedXForwardedFor_DoesNotChangePartitionKey()
    {
        using var isolatedFactory = CreateIsolatedRateLimitFactory();
        var client = isolatedFactory.CreateClient();

        // Send 5 requests with varying spoofed X-Forwarded-For headers from an untrusted client
        for (var i = 0; i < 5; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
            {
                Content = new StringContent("{\"email\":\"\",\"password\":\"\"}", Encoding.UTF8, "application/json")
            };
            req.Headers.Add("X-Forwarded-For", $"203.0.113.{i + 1}");

            var res = await client.SendAsync(req);
            res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // 6th request with yet another spoofed IP should still be throttled because
        // the untrusted proxy is ignored by UseForwardedHeaders, sharing the same partition key
        using var sixthReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = new StringContent("{\"email\":\"\",\"password\":\"\"}", Encoding.UTF8, "application/json")
        };
        sixthReq.Headers.Add("X-Forwarded-For", "203.0.113.99");

        var sixthRes = await client.SendAsync(sixthReq);
        sixthRes.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Low_EmailConfirmation_HasLooserRateLimitPolicy()
    {
        using var isolatedFactory = CreateIsolatedRateLimitFactory();
        var client = isolatedFactory.CreateClient();

        // auth-email policy allows 10 requests instead of 5
        for (var i = 0; i < 6; i++)
        {
            var res = await client.GetAsync($"/api/v1/auth/confirm-email?userId={Guid.NewGuid()}&token=badtoken");
            // The 6th request must NOT be 429 (it returns 400 Bad Request because token is invalid)
            res.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }
    }

    private static WebApplicationFactory<Program> CreateIsolatedRateLimitFactory()
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");

                builder.UseSetting("Jwt:Key", "TestOnly_JwtKey_32BytesMinimum_!!");
                builder.UseSetting("Jwt:Issuer", "ElevenAcademy");
                builder.UseSetting("Jwt:Audience", "ElevenAcademyClient");
                builder.UseSetting("SuperAdmin:Email", "admin@example.com");
                builder.UseSetting("SuperAdmin:Password", "TestAdmin123!");
                builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:4200");
                builder.UseSetting("RateLimiting:AuthPermitLimit", "5");
                builder.UseSetting("RateLimiting:AuthWindowMinutes", "1");
                builder.UseSetting("Forwarded:KnownProxies", "");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Key"] = "TestOnly_JwtKey_32BytesMinimum_!!",
                        ["Jwt:Issuer"] = "ElevenAcademy",
                        ["Jwt:Audience"] = "ElevenAcademyClient",
                        ["SuperAdmin:Email"] = "admin@example.com",
                        ["SuperAdmin:Password"] = "TestAdmin123!",
                        ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
                        ["RateLimiting:AuthPermitLimit"] = "5",
                        ["RateLimiting:AuthWindowMinutes"] = "1",
                        // Ensure no public internet IPs are marked as known proxies
                        ["Forwarded:KnownProxies"] = ""
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddTransient<IStartupFilter, RemoteIpStartupFilter>();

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
    }

    private sealed class MockHealthyDbCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(HealthCheckResult.Healthy("ok"));
    }

    private sealed class RemoteIpStartupFilter : IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(nextMiddleware => async context =>
                {
                    context.Connection.RemoteIpAddress ??= IPAddress.Parse("198.51.100.1");
                    await nextMiddleware(context);
                });
                next(app);
            };
        }
    }
}
