using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Eleven.Api.IntegrationTests.Security;

public class AuthRateLimitTests
{
    [Theory]
    [InlineData(false, 5, 10, 3, 60)]
    [InlineData(true, 2, 4, 1, 120)]
    public async Task SameClient_ExhaustsEachRouteIndependently_AndGetsLocalizedRetryAdvice(
        bool customLimits, int login, int refresh, int forgot, int windowSeconds)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", "Server=localhost;Database=Unused;Integrated Security=true");
            builder.UseSetting("Database:AutoMigrate", "false");
            builder.UseSetting("Seeding:DemoDataEnabled", "false");
            builder.UseSetting("Admissions:WorkerEnabled", "false");
            builder.UseSetting("Overdue:Enabled", "false");
            builder.UseSetting("Notifications:InstallmentJobEnabled", "false");
            builder.UseSetting("Jwt:Key", "TestOnly_JwtKey_32BytesMinimum_!!");
            builder.UseSetting("Cors:AllowedOrigins:0", "https://frontend.example");
            if (customLimits)
            {
                builder.UseSetting("RateLimiting:LoginPermitLimit", "2");
                builder.UseSetting("RateLimiting:RefreshPermitLimit", "4");
                builder.UseSetting("RateLimiting:ForgotPasswordPermitLimit", "1");
                builder.UseSetting("RateLimiting:AuthWindowMinutes", "2");
            }
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", "https://frontend.example");

        static StringContent MalformedJson() => new("{", System.Text.Encoding.UTF8, "application/json");

        foreach (var (route, permits) in new[] { ("login", login), ("refresh", refresh), ("forgot-password", forgot) })
        {
            var path = $"/api/v1/auth/{route}";
            // Malformed JSON stops at model binding, keeping the real middleware independent of SQL.
            for (var i = 0; i < permits; i++)
            {
                using var allowed = await client.PostAsync(path, MalformedJson());
                Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
            }

            foreach (var language in new[] { "en", "ar" })
            {
                using var rejected = await client.PostAsync($"{path}?lang={language}", MalformedJson());
                Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
                Assert.InRange(rejected.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, windowSeconds);
                Assert.Contains("Retry-After", rejected.Headers.GetValues("Access-Control-Expose-Headers"));
                Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
                var problem = await rejected.Content.ReadFromJsonAsync<ProblemDetails>();
                Assert.Equal(429, problem!.Status);
                Assert.Equal(path, problem.Instance);
                Assert.Equal(language == "en" ? "Too many requests" : "طلبات كثيرة جدًا", problem.Title);
                Assert.Contains("Retry-After", problem.Detail);
            }
        }
    }
}
