using System.Net;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class StatusEndpointTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public StatusEndpointTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetStatus_ShouldReturn200AndOperationalInfo()
    {
        var response = await _client.GetAsync("/api/v1/status");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();
        content.Should().NotBeNullOrEmpty();

        using var jsonDoc = JsonDocument.Parse(content);
        var root = jsonDoc.RootElement;
        root.GetProperty("service").GetString().Should().Be("Eleven Academy API");
        root.GetProperty("version").GetString().Should().Be("v1");
        root.GetProperty("status").GetString().Should().Be("Operational");
    }
}

