using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class SwaggerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public SwaggerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task RootUrl_ShouldRedirectToSwagger()
    {
        var clientWithoutRedirect = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await clientWithoutRedirect.GetAsync("/");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location.Should().NotBeNull();
        response.Headers.Location!.OriginalString.Should().Be("/swagger");
    }

    [Fact]
    public async Task SwaggerJson_ShouldReturnOpenApiDocumentWithRegisteredEndpoints()
    {
        var response = await _client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        var root = doc.RootElement;

        root.GetProperty("openapi").GetString().Should().StartWith("3.");
        root.GetProperty("info").GetProperty("title").GetString().Should().Be("Eleven Academy API");
        root.GetProperty("info").GetProperty("version").GetString().Should().Be("v1");

        // Verify that the status and auth endpoints are registered in swagger paths
        var paths = root.GetProperty("paths");
        paths.TryGetProperty("/api/v1/Status", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/register", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/login", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/refresh", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/logout", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/confirm-email", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/resend-confirmation", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/forgot-password", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/Auth/reset-password", out _).Should().BeTrue();
    }

    [Fact]
    public async Task SwaggerUI_ShouldReturn200AndHtmlPage()
    {
        var response = await _client.GetAsync("/swagger/index.html");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/html");
    }
}

