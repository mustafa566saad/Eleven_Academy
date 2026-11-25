using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Eleven.Api.IntegrationTests.Api;

[Collection("IntegrationTests")]
public class SwaggerOpenApiTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact]
    public async Task GetSwaggerJson_ReturnsValidOpenApiDocumentWithSecurityAndCorePaths()
    {
        using var devFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
        });

        using var client = devFactory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        root.TryGetProperty("openapi", out var openapiVersion).Should().BeTrue();
        openapiVersion.GetString().Should().StartWith("3.");

        var info = root.GetProperty("info");
        info.GetProperty("title").GetString().Should().Be("Eleven Academy API");
        info.GetProperty("version").GetString().Should().Be("v1");

        var securitySchemes = root.GetProperty("components").GetProperty("securitySchemes");
        securitySchemes.TryGetProperty("Bearer", out _).Should().BeTrue();

        var paths = root.GetProperty("paths");
        var pathKeys = paths.EnumerateObject()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var expectedPaths = new[]
        {
            "/api/v1/auth/login",
            "/api/v1/courses",
            "/api/v1/admin/dashboard",
            "/api/v1/admin/audit-logs",
            "/api/v1/me/evaluations/progress",
            "/api/v1/me/notifications"
        };

        foreach (var expectedPath in expectedPaths)
        {
            pathKeys.Contains(expectedPath).Should().BeTrue(
                $"OpenAPI document should include path {expectedPath}");
        }
    }
}
