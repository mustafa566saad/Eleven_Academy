using System.Net;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class HealthCheckTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public HealthCheckTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetHealth_ShouldReturn200AndHealthyStatus()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();
        content.Should().NotBeNullOrEmpty();

        using var jsonDoc = JsonDocument.Parse(content);
        var root = jsonDoc.RootElement;
        root.GetProperty("status").GetString().Should().Be("Healthy");
    }
}

